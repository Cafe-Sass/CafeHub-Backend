using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Media.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Media.Commands
{
    public sealed class InitiateMediaUploadCommandHandler(
        IMediaUploadStore store,
        IMediaStorage storage,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContextAccessor,
        TimeProvider timeProvider,
        MediaUploadPolicy policy)
        : ICommandHandler<InitiateMediaUploadCommand, MediaUploadInitiationResponse>
    {
        public async Task<Result<MediaUploadInitiationResponse>> Handle(
            InitiateMediaUploadCommand command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!MediaActor.TryGetContext(currentUser, tenantContextAccessor, out var actorId, out var tenant))
            {
                return Result.Failure<MediaUploadInitiationResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            if (!MediaPresignedPurposes.Supports(command.Purpose))
            {
                return Result.Failure<MediaUploadInitiationResponse>(MediaErrors.PurposeNotAllowed());
            }

            if (!MediaContentTypes.TryParse(command.ContentType, out var contentType)
                || !MediaPurposes.Allows(command.Purpose, contentType))
            {
                return Result.Failure<MediaUploadInitiationResponse>(MediaErrors.ContentTypeNotAllowed());
            }

            var now = timeProvider.GetUtcNow();
            var expiresAt = now.Add(policy.UrlLifetime);
            var scope = MediaScope.ForTenant(tenant.TenantId);
            var temporaryKey = MediaKey.Create(scope);
            var finalKey = MediaKey.Create(scope);
            var uploadId = Guid.CreateVersion7();
            var normalizedContentType = MediaContentTypes.ToContentType(contentType);

            var url = await storage.CreateUploadUrlAsync(
                new MediaUploadUrlRequest(
                    temporaryKey,
                    uploadId,
                    tenant.TenantId,
                    tenant.Slug!,
                    "PUT",
                    normalizedContentType,
                    policy.MaxBytes,
                    expiresAt),
                cancellationToken);
            if (url.IsFailure)
            {
                return Result.Failure<MediaUploadInitiationResponse>(url.Error!);
            }

            var upload = MediaUpload.Create(
                uploadId,
                temporaryKey.Value,
                finalKey.Value,
                command.Purpose.ToString(),
                normalizedContentType,
                policy.MaxBytes,
                actorId,
                now,
                expiresAt);
            await store.AddAsync(upload, cancellationToken);

            return Result.Success(new MediaUploadInitiationResponse(
                upload.Id,
                url.Value.Url,
                url.Value.Method,
                url.Value.Headers,
                upload.ExpiresAt,
                upload.MaxBytes));
        }
    }
}
