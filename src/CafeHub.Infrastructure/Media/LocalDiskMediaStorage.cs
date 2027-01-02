using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Media
{
    public sealed class LocalDiskMediaStorage : IMediaStorage
    {
        private const int CopyBufferSize = 81920;

        private readonly MediaOptions options;
        private readonly ILogger<LocalDiskMediaStorage> logger;
        private readonly ILocalMediaUploadSignature signature;
        private readonly string rootDirectory;
        private readonly string rootDirectoryPrefix;

        public LocalDiskMediaStorage(
            MediaOptions options,
            ILogger<LocalDiskMediaStorage> logger,
            ILocalMediaUploadSignature signature)
        {
            this.options = options;
            this.logger = logger;
            this.signature = signature ?? throw new ArgumentNullException(nameof(signature));
            rootDirectory = options.RootDirectory;
            rootDirectoryPrefix = Path.EndsInDirectorySeparator(rootDirectory)
                ? rootDirectory
                : rootDirectory + Path.DirectorySeparatorChar;
        }

        public async Task<Result<MediaStorageResult>> SaveAsync(
            MediaKey key,
            Stream content,
            CancellationToken cancellationToken)
        {
            if (content is null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            var path = ResolvePath(key);
            if (File.Exists(path))
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.KeyExists());
            }

            var directory = Path.GetDirectoryName(path);
            if (directory is null)
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.StorageFailed());
            }

            Directory.CreateDirectory(directory);
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var size = 0L;

            try
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var destination = new FileStream(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    CopyBufferSize,
                    FileOptions.Asynchronous))
                {
                    var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
                    try
                    {
                        int read;
                        while ((read = await content.ReadAsync(buffer.AsMemory(0, CopyBufferSize), cancellationToken)) > 0)
                        {
                            size += read;
                            if (size > options.MaxBytes)
                            {
                                return Result.Failure<MediaStorageResult>(MediaErrors.TooLarge());
                            }

                            hash.AppendData(buffer, 0, read);
                            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        }
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(buffer);
                    }
                }

                if (size == 0)
                {
                    return Result.Failure<MediaStorageResult>(MediaErrors.InvalidFile());
                }

                File.Move(temporaryPath, path);
                var sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
                logger.LogInformation("Stored a media file of {Size} bytes.", size);

                return Result.Success(new MediaStorageResult(key, size, sha256));
            }
            catch (IOException)
            {
                var error = File.Exists(path) ? MediaErrors.KeyExists() : MediaErrors.StorageFailed();
                logger.LogWarning("A media file could not be stored; {Reason}.", error.Code);

                return Result.Failure<MediaStorageResult>(error);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        public Task<Stream?> OpenAsync(MediaKey key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = ResolvePath(key);

            if (!File.Exists(path))
            {
                return Task.FromResult<Stream?>(null);
            }

            Stream stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                CopyBufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            return Task.FromResult<Stream?>(stream);
        }

        public Task<bool> ExistsAsync(MediaKey key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(File.Exists(ResolvePath(key)));
        }

        public Task<bool> DeleteAsync(MediaKey key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = ResolvePath(key);

            if (!File.Exists(path))
            {
                return Task.FromResult(false);
            }

            File.Delete(path);
            logger.LogInformation("Deleted a media file.");

            return Task.FromResult(true);
        }

        public Task<Result<MediaUploadUrl>> CreateUploadUrlAsync(
            MediaUploadUrlRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (request.Key.Scope.TenantId != request.TenantId
                || string.IsNullOrWhiteSpace(request.TenantSlug)
                || !string.Equals(request.Method, "PUT", StringComparison.Ordinal))
            {
                return Task.FromResult(Result.Failure<MediaUploadUrl>(MediaErrors.UploadUrlInvalid()));
            }

            var token = signature.Sign(
                request.TenantId,
                request.UploadId,
                request.Key.Value,
                request.Method,
                request.ContentType,
                request.MaxBytes,
                request.ExpiresAt);
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"/t/{Uri.EscapeDataString(request.TenantSlug)}/api/v1/media/uploads/{request.UploadId:D}/content?expires={request.ExpiresAt.ToUnixTimeSeconds()}&signature={Uri.EscapeDataString(token)}");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Content-Type"] = request.ContentType,
            };

            return Task.FromResult(Result.Success(new MediaUploadUrl(url, request.Method, headers)));
        }

        public Task<Result> CopyAsync(
            MediaKey sourceKey, MediaKey destinationKey, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourcePath = ResolvePath(sourceKey);
            var destinationPath = ResolvePath(destinationKey);

            if (!File.Exists(sourcePath))
            {
                return Task.FromResult(Result.Failure(MediaErrors.UploadNotReady()));
            }

            if (File.Exists(destinationPath))
            {
                return Task.FromResult(Result.Failure(MediaErrors.KeyExists()));
            }

            var directory = Path.GetDirectoryName(destinationPath);
            if (directory is null)
            {
                return Task.FromResult(Result.Failure(MediaErrors.StorageFailed()));
            }

            Directory.CreateDirectory(directory);
            var temporaryPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.Copy(sourcePath, temporaryPath, overwrite: false);
                File.Move(temporaryPath, destinationPath, overwrite: false);
                logger.LogInformation("Copied a media file to a new final key.");

                return Task.FromResult(Result.Success());
            }
            catch (IOException)
            {
                var error = File.Exists(destinationPath) ? MediaErrors.KeyExists() : MediaErrors.StorageFailed();
                logger.LogWarning("A media file could not be copied; {Reason}.", error.Code);

                return Task.FromResult(Result.Failure(error));
            }
            catch (UnauthorizedAccessException)
            {
                logger.LogWarning("A media file could not be copied; access denied.");

                return Task.FromResult(Result.Failure(MediaErrors.StorageFailed()));
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        private string ResolvePath(MediaKey key)
        {
            var relativePath = Path.Combine(key.Value.Split('/'));
            var path = Path.GetFullPath(Path.Combine(rootDirectory, relativePath));

            if (!path.StartsWith(rootDirectoryPrefix, options.PathComparison))
            {
                throw new InvalidOperationException("The media key resolves outside the configured root path.");
            }

            return path;
        }
    }
}
