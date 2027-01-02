using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.CafeProfile.Commands
{
    public sealed class ConfirmCafeLogoUploadCommandHandler(
        ICafeSettingsReader reader,
        ICafeSettingsWriter writer,
        MediaUploadConfirmationService confirmation,
        IMediaStorage mediaStorage,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContextAccessor)
        : ICommandHandler<ConfirmCafeLogoUploadCommand, CafeProfileResponse>
    {
        public async Task<Result<CafeProfileResponse>> Handle(
            ConfirmCafeLogoUploadCommand command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!MediaActor.TryGetContext(currentUser, tenantContextAccessor, out var actorId, out var tenant))
            {
                return Result.Failure<CafeProfileResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            var profile = await reader.GetAsync(cancellationToken);
            if (profile is null)
            {
                return Result.Failure<CafeProfileResponse>(CafeProfileErrors.NotFound());
            }

            var prepared = await confirmation.PrepareAsync(
                command.UploadId,
                MediaPurpose.BrandingImage,
                actorId,
                tenant.TenantId,
                cancellationToken);
            if (prepared.IsFailure)
            {
                return Result.Failure<CafeProfileResponse>(prepared.Error!);
            }

            var confirmed = prepared.Value;
            var updated = await writer.UpdateLogoAsync(
                confirmed.FinalKey.Value, actorId, cancellationToken);
            if (updated.IsFailure)
            {
                await confirmation.DeleteFinalAsync(confirmed, cancellationToken);
                return updated;
            }

            await confirmation.CompleteAsync(confirmed, cancellationToken);
            await DeletePreviousLogoAsync(
                profile.LogoMediaReference,
                confirmed.FinalKey,
                tenant.TenantId,
                cancellationToken);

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
