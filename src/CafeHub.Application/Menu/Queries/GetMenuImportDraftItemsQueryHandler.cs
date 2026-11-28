using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;

namespace CafeHub.Application.Menu.Queries
{
    public sealed class GetMenuImportDraftItemsQueryHandler(IMenuImportStore store)
        : IQueryHandler<GetMenuImportDraftItemsQuery, IReadOnlyList<MenuImportDraftItemResponse>>
    {
        public async Task<Result<IReadOnlyList<MenuImportDraftItemResponse>>> Handle(
            GetMenuImportDraftItemsQuery query, CancellationToken cancellationToken)
        {
            var session = await store.GetAsync(query.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure<IReadOnlyList<MenuImportDraftItemResponse>>(MenuImportErrors.NotFound());
            }

            var items = await store.ListDraftItemsAsync(query.SessionId, cancellationToken);
            return Result.Success<IReadOnlyList<MenuImportDraftItemResponse>>(
                items.Select(MenuImportDraftItemResponse.From).ToArray());
        }
    }
}
