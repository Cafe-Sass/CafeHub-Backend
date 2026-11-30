using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades;

namespace CafeHub.Infrastructure.Provisioning
{
    internal static class TenantMigrationPlanner
    {
        public static Result<TenantMigrationPlan> Plan(
            TenantMigrationStage stage,
            string targetMigrationId,
            IReadOnlyList<string> knownMigrationIds,
            IReadOnlyCollection<string> appliedMigrationIds)
        {
            if (knownMigrationIds.Count == 0)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.NoMigrationAvailable());
            }

            var targetIndex = TenantMigrationTargets.IndexOf(knownMigrationIds, targetMigrationId);
            var expandIndex = TenantMigrationTargets.IndexOf(
                knownMigrationIds, TenantMigrationTargets.Task47ExpandMigrationId);
            var finalizeIndex = TenantMigrationTargets.IndexOf(
                knownMigrationIds, TenantMigrationTargets.Task47FinalizeMigrationId);

            if (targetIndex < 0 || expandIndex < 0 || finalizeIndex < 0 || expandIndex > finalizeIndex ||
                !string.Equals(
                    targetMigrationId,
                    TenantMigrationTargets.ResolveTarget(stage, knownMigrationIds),
                    StringComparison.Ordinal))
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.TargetNotApproved());
            }

            var known = new HashSet<string>(knownMigrationIds, StringComparer.Ordinal);
            var applied = new HashSet<string>(appliedMigrationIds, StringComparer.Ordinal);
            if (applied.Any(migrationId => !known.Contains(migrationId)))
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.InconsistentHistory());
            }

            var lastAppliedIndex = -1;
            for (var index = 0; index < knownMigrationIds.Count; index++)
            {
                if (applied.Contains(knownMigrationIds[index]))
                {
                    lastAppliedIndex = index;
                }
            }

            for (var index = 0; index <= lastAppliedIndex; index++)
            {
                if (!applied.Contains(knownMigrationIds[index]))
                {
                    return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.InconsistentHistory());
                }
            }

            if (lastAppliedIndex < targetIndex &&
                stage == TenantMigrationStage.Task47Finalization &&
                lastAppliedIndex < expandIndex)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.SchemaNotExpanded());
            }

            if (lastAppliedIndex < targetIndex &&
                stage == TenantMigrationStage.Latest &&
                lastAppliedIndex < finalizeIndex)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.FinalizationRequired());
            }

            var pendingMigrationIds = lastAppliedIndex < targetIndex
                ? knownMigrationIds.Skip(lastAppliedIndex + 1).Take(targetIndex - lastAppliedIndex).ToArray()
                : Array.Empty<string>();

            return Result.Success(new TenantMigrationPlan(stage, targetMigrationId, pendingMigrationIds));
        }
    }
}
