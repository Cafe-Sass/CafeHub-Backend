using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Tables;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed class GetGuestBannersQueryHandler(
        IGuestPromoStore store,
        ITenantContextAccessor tenantContextAccessor,
        TimeProvider timeProvider)
        : IQueryHandler<GetGuestBannersQuery, IReadOnlyList<GuestBannerItem>>
    {
        public async Task<Result<IReadOnlyList<GuestBannerItem>>> Handle(
            GetGuestBannersQuery query, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(query);

            if (!BranchTable.IsValidQrCode(query.Code) || !tenantContextAccessor.GetRequired().IsActive)
            {
                return Result.Failure<IReadOnlyList<GuestBannerItem>>(GuestQrErrors.NotFound());
            }

            var banners = await store.ListByQrCodeAsync(query.Code!, cancellationToken);
            if (banners is null)
            {
                return Result.Failure<IReadOnlyList<GuestBannerItem>>(GuestQrErrors.NotFound());
            }

            var now = timeProvider.GetUtcNow();
            var visible = banners
                .Where(banner => banner.Status == PromoBannerStatus.Active)
                .Where(banner => banner.StartsAt is null || banner.StartsAt <= now)
                .Where(banner => banner.EndsAt is null || banner.EndsAt > now)
                .OrderBy(banner => banner.SortOrder)
                .ThenBy(banner => banner.Id)
                .Select(banner => new GuestBannerItem(banner.Title, banner.Text, banner.ImageMediaKey))
                .ToArray();

            return Result.Success<IReadOnlyList<GuestBannerItem>>(visible);
        }
    }
}
