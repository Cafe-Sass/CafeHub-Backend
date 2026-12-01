using CafeHub.Application.Upgrades;
using CafeHub.Application.Upgrades.Contracts;
using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Persistence.Master.Upgrades
{
    internal sealed class TenantSchemaReconciliationStore(MasterDbContext context)
        : ITenantSchemaReconciliationStore
    {
        public async Task<IReadOnlyList<TenantSchemaReconciliationCandidate>> ListCandidatesAsync(
            string latestMigrationId,
            DateTimeOffset failedSince,
            int maximumCandidates,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(latestMigrationId))
            {
                throw new ArgumentException("The latest migration id is required.", nameof(latestMigrationId));
            }

            if (maximumCandidates <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumCandidates));
            }

            return await BuildCandidatesQuery(latestMigrationId, failedSince, maximumCandidates)
                .ToListAsync(cancellationToken);
        }

        internal IQueryable<TenantSchemaReconciliationCandidate> BuildCandidatesQuery(
            string latestMigrationId,
            DateTimeOffset failedSince,
            int maximumCandidates)
        {
            var runs = context.TenantSchemaUpgradeRuns.AsNoTracking();

            return context.Tenants
                .AsNoTracking()
                .Join(
                    context.TenantDatabases.AsNoTracking(),
                    tenant => tenant.Id,
                    database => database.TenantId,
                    (tenant, database) => new { Tenant = tenant, Database = database })
                .Where(candidate =>
                    candidate.Tenant.LifecycleStatus == TenantLifecycleStatus.Active &&
                    candidate.Database.Status == TenantDatabaseStatus.Provisioned &&
                    (candidate.Database.SchemaMigrationId == null ||
                     candidate.Database.SchemaMigrationId != latestMigrationId) &&
                    !runs.Any(run =>
                        run.TenantId == candidate.Tenant.Id &&
                        (run.Status == TenantSchemaUpgradeRunStatus.Pending ||
                         run.Status == TenantSchemaUpgradeRunStatus.Running)) &&
                    !runs.Any(run =>
                        run.TenantId == candidate.Tenant.Id &&
                        run.Status == TenantSchemaUpgradeRunStatus.Failed &&
                        run.FinishedAt != null &&
                        run.FinishedAt >= failedSince))
                .OrderBy(candidate => candidate.Tenant.Id)
                .Take(maximumCandidates)
                .Select(candidate => new TenantSchemaReconciliationCandidate(
                    candidate.Tenant.Id,
                    candidate.Database.SchemaMigrationId));
        }
    }
}
