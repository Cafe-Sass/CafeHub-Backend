using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed class ListPromoBannersQueryHandler(IPromoBannerStore store, PaginationOptions options)
        : IQueryHandler<ListPromoBannersQuery, OffsetPage<PromoBannerResponse>>
    {
        public async Task<Result<OffsetPage<PromoBannerResponse>>> Handle(
            ListPromoBannersQuery query, CancellationToken cancellationToken)
        {
            var paging = query.Paging;
            return Result.Success(await store.ListAsync(
                paging.Page, options.ResolvePageSize(paging.PageSize), paging.IncludeTotalCount, cancellationToken));
        }
    }
}
