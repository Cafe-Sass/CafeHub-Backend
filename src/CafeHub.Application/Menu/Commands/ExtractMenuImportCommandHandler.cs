using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class ExtractMenuImportCommandHandler(
        IMenuImportStore store,
        IMenuExtractionProvider provider,
        TimeProvider timeProvider)
        : ICommandHandler<ExtractMenuImportCommand, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            ExtractMenuImportCommand command, CancellationToken cancellationToken)
        {
            var session = await store.FindAsync(command.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotFound());
            }

            if (session.Status is MenuImportSessionStatus.Applied or MenuImportSessionStatus.Discarded)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotReviewable());
            }

            var extraction = await provider.ExtractAsync(session.MediaKey, cancellationToken);
            var now = timeProvider.GetUtcNow();
            if (extraction.IsFailure)
            {
                if (extraction.Error!.Code == MenuImportErrors.ProviderNotConfiguredCode)
                {
                    return Result.Failure<MenuImportSessionResponse>(extraction.Error);
                }

                session.MarkFailed(MenuImportErrors.ExtractionFailedCode, now);
                var failed = await store.SaveAsync(session, cancellationToken);
                return failed.IsSuccess
                    ? Result.Failure<MenuImportSessionResponse>(MenuImportErrors.ExtractionFailed())
                    : Result.Failure<MenuImportSessionResponse>(failed.Error!);
            }

            var activeProductNames = await store.ListActiveProductNamesAsync(cancellationToken);
            var drafts = MenuImportDraftValidator.CreateDrafts(
                session.Id, extraction.Value, activeProductNames, now);
            session.MarkExtracted(now);
            return await store.ReplaceDraftsAsync(session, drafts, cancellationToken);
        }
    }
}
