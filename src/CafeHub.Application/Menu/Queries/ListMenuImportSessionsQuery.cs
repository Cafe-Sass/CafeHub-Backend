using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;

namespace CafeHub.Application.Menu.Queries
{
    public sealed record ListMenuImportSessionsQuery(OffsetPageRequest Paging)
        : IQuery<OffsetPage<MenuImportSessionResponse>>;
}
