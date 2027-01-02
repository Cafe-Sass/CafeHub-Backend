using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Media.Commands
{
    public sealed class UploadSignedMediaCommandHandler(
        IMediaUploadStore store,
        IMediaStorage storage,
        ILocalMediaUploadSignature signature,
        ITenantContextAccessor tenantContextAccessor,
        TimeProvider timeProvider)
        : ICommandHandler<UploadSignedMediaCommand>
    {
        public async Task<Result> Handle(
            UploadSignedMediaCommand command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var tenant = tenantContextAccessor.GetRequired();
            if (!tenant.IsActive
                || command.Content is null
                || command.ExpiresUnixSeconds is null
                || string.IsNullOrWhiteSpace(command.Signature)
                || !MediaContentTypes.TryParse(command.ContentType, out var headerContentType))
            {
                return Result.Failure(MediaErrors.UploadUrlInvalid());
            }

            var upload = await store.FindAsync(command.UploadId, cancellationToken);
            if (upload is null
                || upload.Status != MediaUploadStatus.Pending
                || upload.ExpiresAt.ToUnixTimeSeconds() != command.ExpiresUnixSeconds.Value
                || !MediaKey.TryParse(upload.TemporaryMediaKey, out var temporaryKey)
                || temporaryKey is null
                || temporaryKey.Scope.TenantId != tenant.TenantId
                || !MediaContentTypes.TryParse(upload.ContentType, out var storedContentType)
                || storedContentType != headerContentType)
            {
                return Result.Failure(MediaErrors.UploadUrlInvalid());
            }

            var now = timeProvider.GetUtcNow();
            if (now >= upload.ExpiresAt)
            {
                return Result.Failure(MediaErrors.UploadUrlInvalid());
            }

            if (!signature.Verify(
                    tenant.TenantId,
                    upload.Id,
                    upload.TemporaryMediaKey,
                    "PUT",
                    upload.ContentType,
                    upload.MaxBytes,
                    upload.ExpiresAt,
                    command.Signature))
            {
                return Result.Failure(MediaErrors.UploadUrlInvalid());
            }

            var saved = await storage.SaveAsync(temporaryKey, command.Content, cancellationToken);
            return saved.IsSuccess ? Result.Success() : Result.Failure(saved.Error!);
        }
    }
}
