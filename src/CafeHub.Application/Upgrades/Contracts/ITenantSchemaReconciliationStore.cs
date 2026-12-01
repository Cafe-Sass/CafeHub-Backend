namespace CafeHub.Application.Upgrades.Contracts
{
    /// <summary>
    /// Persistence port for the active tenants whose recorded schema migration is behind the build.
    /// Implemented in Infrastructure against the Master database.
    /// </summary>
    public interface ITenantSchemaReconciliationStore
    {
        Task<IReadOnlyList<TenantSchemaReconciliationCandidate>> ListCandidatesAsync(
            string latestMigrationId,
            DateTimeOffset failedSince,
            int maximumCandidates,
            CancellationToken cancellationToken);
    }
}
