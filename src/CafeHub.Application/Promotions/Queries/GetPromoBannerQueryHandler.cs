using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed class GetPromoBannerQueryHandler(IPromoBannerStore store)
        : IQueryHandler<GetPromoBannerQuery, PromoBannerResponse>
    {
        public async Task<Result<PromoBannerResponse>> Handle(
            GetPromoBannerQuery query, CancellationToken cancellationToken)
        {
            var banner = await store.GetAsync(query.Id, cancellationToken);
            return banner is null
                ? Result.Failure<PromoBannerResponse>(PromotionsErrors.NotFound())
                : Result.Success(banner);
        }
    }
}
