using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed record ListPromoBannersQuery(OffsetPageRequest Paging)
        : IQuery<OffsetPage<PromoBannerResponse>>;
}
