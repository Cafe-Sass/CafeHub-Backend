using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Tables;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.Media.Queries
{
    public sealed class GetGuestMediaQueryHandler(
        IMediaStorage storage,
        ICafeSettingsReader cafeSettingsReader,
        IGuestPromoStore promoStore,
        ITenantContextAccessor tenantContextAccessor,
        TimeProvider timeProvider)
        : IQueryHandler<GetGuestMediaQuery, GuestMediaFile>
    {
        public async Task<Result<GuestMediaFile>> Handle(
            GetGuestMediaQuery query, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(query);

            var tenantContext = tenantContextAccessor.GetRequired();
            if (!tenantContext.IsActive
                || !MediaKey.TryParse(query.Key, out var key)
                || key is null
                || key.Scope.TenantId != tenantContext.TenantId)
            {
                return Result.Failure<GuestMediaFile>(GuestQrErrors.NotFound());
            }

            if (!await IsPublicMediaKeyAsync(key, cancellationToken))
            {
                return Result.Failure<GuestMediaFile>(GuestQrErrors.NotFound());
            }

            var content = await storage.OpenAsync(key, cancellationToken);
            if (content is null)
            {
                return Result.Failure<GuestMediaFile>(GuestQrErrors.NotFound());
            }

            var detected = MediaFileValidator.Detect(content);
            if (detected is null || !MediaPurposes.Allows(MediaPurpose.BrandingImage, detected.Value))
            {
                await content.DisposeAsync();
                return Result.Failure<GuestMediaFile>(GuestQrErrors.NotFound());
            }

            content.Position = 0;
            return Result.Success(new GuestMediaFile(
                content,
                MediaContentTypes.ToContentType(detected.Value)));
        }

        private async Task<bool> IsPublicMediaKeyAsync(MediaKey key, CancellationToken cancellationToken)
        {
            var profile = await cafeSettingsReader.GetAsync(cancellationToken);
            if (string.Equals(profile?.LogoMediaReference, key.Value, StringComparison.Ordinal))
            {
                return true;
            }

            return await promoStore.IsPublicImageKeyAsync(
                key.Value, timeProvider.GetUtcNow(), cancellationToken);
        }
    }
}
