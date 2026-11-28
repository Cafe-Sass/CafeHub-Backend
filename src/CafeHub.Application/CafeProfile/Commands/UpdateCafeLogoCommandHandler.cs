using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.CafeProfile.Commands
{
    public sealed class UpdateCafeLogoCommandHandler(
        ICafeSettingsReader reader,
        ICafeSettingsWriter writer,
        IMediaUploadService mediaUploadService,
        IMediaStorage mediaStorage,
        ICurrentTenantUser currentTenantUser,
        ITenantContextAccessor tenantContextAccessor)
        : ICommandHandler<UpdateCafeLogoCommand, CafeProfileResponse>
    {
        public async Task<Result<CafeProfileResponse>> Handle(
            UpdateCafeLogoCommand command, CancellationToken cancellationToken)
        {
            var tenantContext = tenantContextAccessor.GetRequired();
            var userId = currentTenantUser.UserId;
            if (!currentTenantUser.IsAuthenticated
                || userId is null
                || userId == Guid.Empty
                || currentTenantUser.TenantId is null
                || currentTenantUser.TenantId != tenantContext.TenantId
                || !tenantContext.IsActive)
            {
                return Result.Failure<CafeProfileResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            if (command.Content is null)
            {
                return Result.Failure<CafeProfileResponse>(CafeProfileErrors.LogoFileRequired());
            }

            var profile = await reader.GetAsync(cancellationToken);
            if (profile is null)
            {
                return Result.Failure<CafeProfileResponse>(CafeProfileErrors.NotFound());
            }

            var upload = await mediaUploadService.UploadAsync(
                MediaScope.ForTenant(tenantContext.TenantId),
                MediaPurpose.BrandingImage,
                command.Content,
                cancellationToken);
            if (upload.IsFailure)
            {
                return Result.Failure<CafeProfileResponse>(upload.Error!);
            }

            var logoKey = upload.Value.Key;
            var updated = await writer.UpdateLogoAsync(logoKey.Value, userId.Value, cancellationToken);
            if (updated.IsFailure)
            {
                return updated;
            }

            await DeletePreviousLogoAsync(profile.LogoMediaReference, logoKey, tenantContext.TenantId, cancellationToken);
            return updated;
        }

        private async Task DeletePreviousLogoAsync(
            string? previousReference,
            MediaKey currentKey,
            Guid tenantId,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(previousReference)
                || string.Equals(previousReference, currentKey.Value, StringComparison.Ordinal)
                || !MediaKey.TryParse(previousReference, out var previousKey)
                || previousKey!.Scope.TenantId != tenantId)
            {
                return;
            }

            await mediaStorage.DeleteAsync(previousKey, cancellationToken);
        }
    }
}
