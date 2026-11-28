using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;

namespace CafeHub.Application.Menu.Queries
{
    public sealed class ListMenuImportSessionsQueryHandler(IMenuImportStore store, PaginationOptions options)
        : IQueryHandler<ListMenuImportSessionsQuery, OffsetPage<MenuImportSessionResponse>>
    {
        public async Task<Result<OffsetPage<MenuImportSessionResponse>>> Handle(
            ListMenuImportSessionsQuery query, CancellationToken cancellationToken)
        {
            var paging = query.Paging;
            return Result.Success(await store.ListAsync(
                paging.Page, options.ResolvePageSize(paging.PageSize), paging.IncludeTotalCount, cancellationToken));
        }
    }
}
