using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedTenantSchemaGuard(ITenantMigrationApplicator migrationApplicator)
    {
        public async Task<Result> EnsureReadyAsync(string slug, CancellationToken cancellationToken)
        {
            var planResult = await migrationApplicator.PlanAsync(
                TenantDatabaseNaming.DatabaseName(slug),
                TenantMigrationStage.Provisioning,
                cancellationToken);
            if (planResult.IsFailure)
            {
                return Result.Failure(planResult.Error!);
            }

            return planResult.Value!.PendingMigrationIds.Count == 0
                ? Result.Success()
                : Result.Failure(SeedErrors.TenantSchemaBehind(slug));
        }
    }
}
