using System.Globalization;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.DTOs
{
    public sealed record PromoBannerResponse(
        Guid Id,
        string Title,
        string Text,
        string ImageMediaKey,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        int SortOrder,
        string Status,
        string ConcurrencyToken)
    {
        public static PromoBannerResponse From(PromoBanner banner, uint version) => new(
            banner.Id,
            banner.Title,
            banner.Text,
            banner.ImageMediaKey,
            banner.StartsAt,
            banner.EndsAt,
            banner.SortOrder,
            banner.Status.ToString(),
            version.ToString(CultureInfo.InvariantCulture));
    }
}
