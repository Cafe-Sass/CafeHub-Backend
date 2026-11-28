using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;

namespace CafeHub.Application.Menu.Queries
{
    public sealed class GetMenuImportSessionQueryHandler(IMenuImportStore store)
        : IQueryHandler<GetMenuImportSessionQuery, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            GetMenuImportSessionQuery query, CancellationToken cancellationToken)
        {
            var session = await store.GetAsync(query.Id, cancellationToken);
            return session is null
                ? Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotFound())
                : Result.Success(session);
        }
    }
}
