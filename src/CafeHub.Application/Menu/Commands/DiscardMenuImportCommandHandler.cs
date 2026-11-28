using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class DiscardMenuImportCommandHandler(
        IMenuImportStore store, TimeProvider timeProvider)
        : ICommandHandler<DiscardMenuImportCommand, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            DiscardMenuImportCommand command, CancellationToken cancellationToken)
        {
            var session = await store.FindAsync(command.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotFound());
            }

            if (session.Status == MenuImportSessionStatus.Applied)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotReviewable());
            }

            session.Discard(timeProvider.GetUtcNow());
            return await store.SaveAsync(session, cancellationToken);
        }
    }
}
