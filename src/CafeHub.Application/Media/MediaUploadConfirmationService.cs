using System.Buffers;
using System.Security.Cryptography;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media.Contracts;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Media
{
    public sealed record ConfirmedMediaUpload(
        MediaUpload Upload,
        MediaKey FinalKey,
        long Size,
        string Sha256);

    public sealed class MediaUploadConfirmationService(
        IMediaUploadStore store,
        IMediaStorage storage,
        TimeProvider timeProvider)
    {
        private const int CopyBufferSize = 81920;

        public async Task<Result<ConfirmedMediaUpload>> PrepareAsync(
            Guid uploadId,
            MediaPurpose expectedPurpose,
            Guid actorId,
            Guid tenantId,
            CancellationToken cancellationToken)
        {
            if (!MediaPresignedPurposes.Supports(expectedPurpose))
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadNotFound());
            }

            var upload = await store.FindAsync(uploadId, cancellationToken);
            if (upload is null
                || upload.CreatedBy != actorId
                || !string.Equals(upload.Purpose, expectedPurpose.ToString(), StringComparison.Ordinal)
                || !TryGetKeys(upload, tenantId, out var temporaryKey, out var finalKey))
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadNotFound());
            }

            if (upload.Status == MediaUploadStatus.Confirmed)
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadAlreadyConfirmed());
            }

            if (upload.Status == MediaUploadStatus.Rejected)
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadRejected());
            }

            var now = timeProvider.GetUtcNow();
            if (now >= upload.ExpiresAt)
            {
                await storage.DeleteAsync(temporaryKey, cancellationToken);
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadExpired());
            }

            if (!MediaContentTypes.TryParse(upload.ContentType, out var expectedContentType)
                || !MediaPurposes.Allows(expectedPurpose, expectedContentType))
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.InvalidFile());
            }

            if (!await storage.ExistsAsync(temporaryKey, cancellationToken))
            {
                return Result.Failure<ConfirmedMediaUpload>(MediaErrors.UploadNotReady());
            }

            var copied = await storage.CopyAsync(temporaryKey, finalKey, cancellationToken);
            if (copied.IsFailure)
            {
                return Result.Failure<ConfirmedMediaUpload>(copied.Error!);
            }

            var validation = await ValidateFinalAsync(upload, finalKey, expectedPurpose, expectedContentType, cancellationToken);
            if (validation.IsFailure)
            {
                await storage.DeleteAsync(finalKey, cancellationToken);
                await storage.DeleteAsync(temporaryKey, cancellationToken);
                return Result.Failure<ConfirmedMediaUpload>(validation.Error!);
            }

            return Result.Success(new ConfirmedMediaUpload(
                upload,
                finalKey,
                validation.Value.Size,
                validation.Value.Sha256));
        }

        public async Task CompleteAsync(ConfirmedMediaUpload confirmed, CancellationToken cancellationToken)
        {
            confirmed.Upload.Confirm(confirmed.Size, confirmed.Sha256, timeProvider.GetUtcNow());
            await store.SaveAsync(confirmed.Upload, cancellationToken);

            if (MediaKey.TryParse(confirmed.Upload.TemporaryMediaKey, out var temporaryKey)
                && temporaryKey is not null)
            {
                await storage.DeleteAsync(temporaryKey, cancellationToken);
            }
        }

        public Task DeleteFinalAsync(ConfirmedMediaUpload confirmed, CancellationToken cancellationToken) =>
            storage.DeleteAsync(confirmed.FinalKey, cancellationToken);

        private async Task<Result<MediaStorageResult>> ValidateFinalAsync(
            MediaUpload upload,
            MediaKey finalKey,
            MediaPurpose expectedPurpose,
            MediaContentType expectedContentType,
            CancellationToken cancellationToken)
        {
            await using var content = await storage.OpenAsync(finalKey, cancellationToken);
            if (content is null)
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.StorageFailed());
            }

            using var buffer = new MemoryStream();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var chunk = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
            var size = 0L;

            try
            {
                int read;
                while ((read = await content.ReadAsync(chunk.AsMemory(0, CopyBufferSize), cancellationToken)) > 0)
                {
                    size += read;
                    if (size > upload.MaxBytes)
                    {
                        return Result.Failure<MediaStorageResult>(MediaErrors.TooLarge());
                    }

                    hash.AppendData(chunk, 0, read);
                    buffer.Write(chunk, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(chunk);
            }

            buffer.Position = 0;
            var validated = MediaFileValidator.Validate(expectedPurpose, buffer, upload.MaxBytes);
            if (validated.IsFailure || validated.Value != expectedContentType)
            {
                return Result.Failure<MediaStorageResult>(MediaErrors.InvalidFile());
            }

            var sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
            return Result.Success(new MediaStorageResult(finalKey, size, sha256));
        }

        private static bool TryGetKeys(
            MediaUpload upload,
            Guid tenantId,
            out MediaKey temporaryKey,
            out MediaKey finalKey)
        {
            temporaryKey = null!;
            finalKey = null!;

            if (!MediaKey.TryParse(upload.TemporaryMediaKey, out var parsedTemporary)
                || parsedTemporary is null
                || parsedTemporary.Scope.TenantId != tenantId
                || !MediaKey.TryParse(upload.FinalMediaKey, out var parsedFinal)
                || parsedFinal is null
                || parsedFinal.Scope.TenantId != tenantId
                || string.Equals(parsedTemporary.Value, parsedFinal.Value, StringComparison.Ordinal))
            {
                return false;
            }

            temporaryKey = parsedTemporary;
            finalKey = parsedFinal;
            return true;
        }
    }
}
