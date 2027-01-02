using System.Buffers;
using System.Net;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Media
{
    public sealed class S3MediaStorage : IMediaStorage
    {
        private const int CopyBufferSize = 81920;

        private readonly IAmazonS3 client;
        private readonly MediaOptions options;
        private readonly ILogger<S3MediaStorage> logger;

        public S3MediaStorage(
            IAmazonS3 client,
            MediaOptions options,
            ILogger<S3MediaStorage> logger)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<Result<MediaStorageResult>> SaveAsync(
            MediaKey key, Stream content, CancellationToken cancellationToken)
        {
            if (content is null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (await ExistsAsync(key, cancellationToken))
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.KeyExists());
            }

            using var buffer = new MemoryStream();
            var chunk = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
            var size = 0L;

            try
            {
                int read;
                while ((read = await content.ReadAsync(chunk.AsMemory(0, CopyBufferSize), cancellationToken)) > 0)
                {
                    size += read;
                    if (size > options.MaxBytes)
                    {
                        return Result.Failure<MediaStorageResult>(MediaErrors.TooLarge());
                    }

                    buffer.Write(chunk, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(chunk);
            }

            if (size == 0)
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.InvalidFile());
            }

            var bytes = buffer.ToArray();
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));

            try
            {
                buffer.Position = 0;
                await client.PutObjectAsync(
                    new PutObjectRequest
                    {
                        BucketName = options.S3.Bucket,
                        Key = key.Value,
                        InputStream = buffer,
                        AutoCloseStream = false,
                    },
                    cancellationToken);
                logger.LogInformation("Stored a media file of {Size} bytes.", size);

                return Result.Success(new MediaStorageResult(key, size, sha256));
            }
            catch (AmazonS3Exception exception)
            {
                logger.LogWarning("A media file could not be stored; {Status}.", exception.StatusCode);
                return Result.Failure<MediaStorageResult>(
                    exception.StatusCode == HttpStatusCode.Conflict ? MediaErrors.KeyExists() : MediaErrors.StorageFailed());
            }
            catch (IOException)
            {
                logger.LogWarning("A media file could not be stored; IO failure.");
                return Result.Failure<MediaStorageResult>(MediaErrors.StorageFailed());
            }
        }

        public async Task<Stream?> OpenAsync(MediaKey key, CancellationToken cancellationToken)
        {
            var buffer = new MemoryStream();
            try
            {
                using var response = await client.GetObjectAsync(
                    new GetObjectRequest
                    {
                        BucketName = options.S3.Bucket,
                        Key = key.Value,
                    },
                    cancellationToken);
                var chunk = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
                var limit = options.MaxBytes + 1;
                try
                {
                    while (buffer.Length < limit)
                    {
                        var read = await response.ResponseStream.ReadAsync(
                            chunk.AsMemory(0, CopyBufferSize), cancellationToken);
                        if (read == 0)
                        {
                            break;
                        }

                        var toWrite = (int)Math.Min(read, limit - buffer.Length);
                        buffer.Write(chunk, 0, toWrite);
                        if (toWrite < read)
                        {
                            break;
                        }
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(chunk);
                }

                buffer.Position = 0;
                return buffer;
            }
            catch (AmazonS3Exception exception) when (IsNotFound(exception))
            {
                buffer.Dispose();
                return null;
            }
            catch (AmazonS3Exception exception)
            {
                buffer.Dispose();
                logger.LogWarning("A media file could not be opened; {Status}.", exception.StatusCode);
                return null;
            }
            catch
            {
                buffer.Dispose();
                throw;
            }
        }

        public async Task<bool> ExistsAsync(MediaKey key, CancellationToken cancellationToken)
        {
            try
            {
                await client.GetObjectMetadataAsync(
                    new GetObjectMetadataRequest
                    {
                        BucketName = options.S3.Bucket,
                        Key = key.Value,
                    },
                    cancellationToken);
                return true;
            }
            catch (AmazonS3Exception exception) when (IsNotFound(exception))
            {
                return false;
            }
            catch (AmazonS3Exception exception)
            {
                logger.LogWarning("A media file could not be probed; {Status}.", exception.StatusCode);
                return false;
            }
        }

        public async Task<bool> DeleteAsync(MediaKey key, CancellationToken cancellationToken)
        {
            if (!await ExistsAsync(key, cancellationToken))
            {
                return false;
            }

            try
            {
                await client.DeleteObjectAsync(
                    new DeleteObjectRequest
                    {
                        BucketName = options.S3.Bucket,
                        Key = key.Value,
                    },
                    cancellationToken);
                logger.LogInformation("Deleted a media file.");
                return true;
            }
            catch (AmazonS3Exception exception)
            {
                logger.LogWarning("A media file could not be deleted; {Status}.", exception.StatusCode);
                return false;
            }
        }

        public Task<Result<MediaUploadUrl>> CreateUploadUrlAsync(
            MediaUploadUrlRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (request.Key.Scope.TenantId != request.TenantId
                || !string.Equals(request.Method, "PUT", StringComparison.Ordinal))
            {
                return Task.FromResult(Result.Failure<MediaUploadUrl>(MediaErrors.UploadUrlInvalid()));
            }

            try
            {
                var presigned = new GetPreSignedUrlRequest
                {
                    BucketName = options.S3.Bucket,
                    Key = request.Key.Value,
                    Verb = HttpVerb.PUT,
                    Expires = request.ExpiresAt.UtcDateTime,
                    ContentType = request.ContentType,
                };
                if (!string.IsNullOrWhiteSpace(options.S3.Endpoint))
                {
                    presigned.Protocol = options.S3.Endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                        ? Protocol.HTTPS
                        : Protocol.HTTP;
                }

                var url = client.GetPreSignedURL(presigned);
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Content-Type"] = request.ContentType,
                };

                return Task.FromResult(Result.Success(new MediaUploadUrl(url, request.Method, headers)));
            }
            catch (Exception exception) when (exception is AmazonS3Exception or InvalidOperationException or ArgumentException)
            {
                logger.LogWarning("A pre-signed upload URL could not be created; {ExceptionType}.", exception.GetType().Name);
                return Task.FromResult(Result.Failure<MediaUploadUrl>(MediaErrors.StorageFailed()));
            }
        }

        public async Task<Result> CopyAsync(
            MediaKey sourceKey, MediaKey destinationKey, CancellationToken cancellationToken)
        {
            if (!await ExistsAsync(sourceKey, cancellationToken))
            {
                return Result.Failure(MediaErrors.UploadNotReady());
            }

            if (await ExistsAsync(destinationKey, cancellationToken))
            {
                return Result.Failure(MediaErrors.KeyExists());
            }

            try
            {
                await client.CopyObjectAsync(
                    new CopyObjectRequest
                    {
                        SourceBucket = options.S3.Bucket,
                        SourceKey = sourceKey.Value,
                        DestinationBucket = options.S3.Bucket,
                        DestinationKey = destinationKey.Value,
                    },
                    cancellationToken);
                logger.LogInformation("Copied a media file to a new final key.");
                return Result.Success();
            }
            catch (AmazonS3Exception exception) when (IsNotFound(exception))
            {
                return Result.Failure(MediaErrors.UploadNotReady());
            }
            catch (AmazonS3Exception exception)
            {
                logger.LogWarning("A media file could not be copied; {Status}.", exception.StatusCode);
                return Result.Failure(MediaErrors.StorageFailed());
            }
        }

        private static bool IsNotFound(AmazonS3Exception exception) =>
            exception.StatusCode == HttpStatusCode.NotFound
            || string.Equals(exception.ErrorCode, "NoSuchKey", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "NotFound", StringComparison.Ordinal);
    }
}
