using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Domain.Tenants;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class ExtractMenuImportCommandHandler(
        IMenuImportStore store,
        IMenuExtractionProvider provider,
        TimeProvider timeProvider,
        ILogger<ExtractMenuImportCommandHandler>? logger = null)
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

            Result<MenuExtractionResult> extraction;
            try
            {
                extraction = await provider.ExtractAsync(session.MediaKey, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger?.LogError(
                    exception,
                    "Menu extraction provider failed for session {SessionId}.",
                    session.Id);
                return await MarkFailedAsync(
                    session,
                    MenuImportErrors.ExtractionUnavailableCode,
                    MenuImportErrors.ExtractionUnavailable(),
                    cancellationToken);
            }

            var now = timeProvider.GetUtcNow();
            if (extraction.IsFailure)
            {
                if (extraction.Error!.Code == MenuImportErrors.ProviderNotConfiguredCode)
                {
                    return Result.Failure<MenuImportSessionResponse>(extraction.Error);
                }

                logger?.LogWarning(
                    "Menu extraction provider returned error {ErrorCode} for session {SessionId}.",
                    extraction.Error.Code,
                    session.Id);

                if (extraction.Error.Code == MenuImportErrors.ExtractionFailedCode)
                {
                    return await MarkFailedAsync(
                        session,
                        MenuImportErrors.ExtractionFailedCode,
                        MenuImportErrors.ExtractionFailed(),
                        cancellationToken);
                }

                return await MarkFailedAsync(
                    session,
                    MenuImportErrors.ExtractionUnavailableCode,
                    MenuImportErrors.ExtractionUnavailable(),
                    cancellationToken);
            }

            var activeProductNames = await store.ListActiveProductNamesAsync(cancellationToken);
            var drafts = MenuImportDraftValidator.CreateDrafts(
                session.Id, extraction.Value, activeProductNames, now);
            session.MarkExtracted(now);
            return await store.ReplaceDraftsAsync(session, drafts, cancellationToken);
        }

        private async Task<Result<MenuImportSessionResponse>> MarkFailedAsync(
            MenuImportSession session,
            string failureCode,
            Error responseError,
            CancellationToken cancellationToken)
        {
            session.MarkFailed(failureCode, timeProvider.GetUtcNow());
            var failed = await store.SaveAsync(session, cancellationToken);
            return failed.IsSuccess
                ? Result.Failure<MenuImportSessionResponse>(responseError)
                : Result.Failure<MenuImportSessionResponse>(failed.Error!);
        }
    }
}
