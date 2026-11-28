using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class RemoveMenuImportDraftItemCommandHandler(
        IMenuImportStore store, TimeProvider timeProvider)
        : ICommandHandler<RemoveMenuImportDraftItemCommand>
    {
        public async Task<Result> Handle(
            RemoveMenuImportDraftItemCommand command, CancellationToken cancellationToken)
        {
            var session = await store.FindAsync(command.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure(MenuImportErrors.NotFound());
            }

            if (session.Status is MenuImportSessionStatus.Applied or MenuImportSessionStatus.Discarded)
            {
                return Result.Failure(MenuImportErrors.NotReviewable());
            }

            var item = await store.FindDraftItemAsync(command.SessionId, command.ItemId, cancellationToken);
            if (item is null || item.Status == MenuImportDraftItemStatus.Applied)
            {
                return Result.Failure(MenuImportErrors.ItemNotFound());
            }

            if (!item.Remove(timeProvider.GetUtcNow()))
            {
                return Result.Success();
            }

            return await store.RemoveDraftItemAsync(item, cancellationToken);
        }
    }
}
