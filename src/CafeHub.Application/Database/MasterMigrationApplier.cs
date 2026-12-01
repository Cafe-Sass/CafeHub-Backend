using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Database
{
    public sealed class MasterMigrationApplier(
        IMasterMigrationBackend backend,
        ILogger<MasterMigrationApplier> logger) : IMasterMigrationApplier
    {
        public async Task<MasterMigrationApplyResult> ApplyAsync(CancellationToken cancellationToken)
        {
            await using var migrationLock = await backend.AcquireLockAsync(cancellationToken);
            var knownMigrationIds = backend.GetKnownMigrationIds();
            var appliedMigrationIds = await backend.GetAppliedMigrationIdsAsync(cancellationToken);
            var pendingMigrationIds = GetPendingMigrationIds(knownMigrationIds, appliedMigrationIds);

            logger.LogInformation(
                "Found {PendingMigrationCount} pending Master migrations.",
                pendingMigrationIds.Count);

            foreach (var migrationId in pendingMigrationIds)
            {
                try
                {
                    await backend.ApplyMigrationAsync(migrationId, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (MasterMigrationApplyException)
                {
                    throw;
                }
                catch (Exception)
                {
                    throw new MasterMigrationApplyException(migrationId);
                }
            }

            var finalMigrationId = pendingMigrationIds.LastOrDefault()
                ?? appliedMigrationIds.LastOrDefault();
            logger.LogInformation(
                "Applied {AppliedMigrationCount} Master migrations; final migration id {FinalMigrationId}.",
                pendingMigrationIds.Count,
                finalMigrationId ?? "none");

            return new MasterMigrationApplyResult(
                pendingMigrationIds.Count,
                pendingMigrationIds.Count,
                finalMigrationId);
        }

        private static IReadOnlyList<string> GetPendingMigrationIds(
            IReadOnlyList<string> knownMigrationIds,
            IReadOnlyList<string> appliedMigrationIds)
        {
            if (knownMigrationIds.Any(string.IsNullOrWhiteSpace)
                || knownMigrationIds.Distinct(StringComparer.Ordinal).Count() != knownMigrationIds.Count
                || !knownMigrationIds.SequenceEqual(
                    knownMigrationIds.OrderBy(migrationId => migrationId, StringComparer.Ordinal),
                    StringComparer.Ordinal)
                || appliedMigrationIds.Any(string.IsNullOrWhiteSpace)
                || appliedMigrationIds.Distinct(StringComparer.Ordinal).Count() != appliedMigrationIds.Count
                || appliedMigrationIds.Count > knownMigrationIds.Count
                || !appliedMigrationIds.SequenceEqual(
                    knownMigrationIds.Take(appliedMigrationIds.Count),
                    StringComparer.Ordinal))
            {
                throw new MasterMigrationHistoryException();
            }

            return knownMigrationIds.Skip(appliedMigrationIds.Count).ToArray();
        }
    }
}
