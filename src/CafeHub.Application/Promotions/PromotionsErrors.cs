using CafeHub.Application.Abstractions.Results;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions
{
    public static class PromotionsErrors
    {
        public const string NotFoundCode = "Promotions.BannerNotFound";
        public const string ConcurrencyConflictCode = "Promotions.ConcurrencyConflict";
        public const string LimitReachedCode = "Promotions.BannerLimitReached";
        public const string InvalidOrderCode = "Promotions.InvalidBannerOrder";

        public static Error NotFound() =>
            Error.NotFound(NotFoundCode, "The promotional banner was not found.");

        public static Error ConcurrencyConflict() =>
            Error.Conflict(ConcurrencyConflictCode, "The promotional banner was modified. Refresh and try again.");

        public static Error LimitReached() =>
            Error.Conflict(LimitReachedCode,
                $"At most {PromoBanner.MaximumActiveBanners} promotional banners can be active.");

        public static Error InvalidOrder() =>
            ValidationError.Create([new("orderedIds", "The order must list every banner exactly once.")]);

        public static Error InvalidConcurrencyToken() =>
            ValidationError.Create([new("concurrencyToken", "The concurrency token is not a valid unsigned integer.")]);

        public static Error ImageRequired() =>
            ValidationError.Create([new("image", "A banner image is required.")]);
    }
}
