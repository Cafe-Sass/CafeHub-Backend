using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Provisioning.Contracts
{
    /// <summary>
    /// Applies and reads the Tenant migration state of a named tenant database only, never Master.
    /// Implemented in Infrastructure against the administrative connection.
    /// </summary>
    public interface ITenantMigrationApplicator
    {
        Task<Result> ApplyAsync(string databaseName, TenantMigrationStage stage, CancellationToken cancellationToken);

        Task<Result> ApplyTargetAsync(string databaseName, string targetMigrationId, CancellationToken cancellationToken);

        Task<Result<TenantMigrationPlan>> PlanAsync(
            string databaseName,
            TenantMigrationStage stage,
            CancellationToken cancellationToken);

        Task<string?> GetLatestAppliedMigrationIdAsync(string databaseName, CancellationToken cancellationToken);
    }
}
