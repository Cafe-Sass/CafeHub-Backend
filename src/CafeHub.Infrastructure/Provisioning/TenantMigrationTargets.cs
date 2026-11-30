using CafeHub.Application.Provisioning;

namespace CafeHub.Infrastructure.Provisioning
{
    internal static class TenantMigrationTargets
    {
        public const string Task47ExpandMigrationId = "20261117233117_ExpandTask47ProductRemediation";

        public const string Task47FinalizeMigrationId = "20261117233501_FinalizeTask47ProductTagIdentity";

        public static string ResolveTarget(
            TenantMigrationStage stage,
            IReadOnlyList<string> knownMigrationIds)
        {
            return stage switch
            {
                TenantMigrationStage.Provisioning => Task47ExpandMigrationId,
                TenantMigrationStage.Routine => Task47ExpandMigrationId,
                TenantMigrationStage.Task47Finalization => Task47FinalizeMigrationId,
                TenantMigrationStage.Latest when knownMigrationIds.Count > 0 => knownMigrationIds[^1],
                _ => string.Empty,
            };
        }

        public static TenantMigrationStage? ResolveStage(
            string targetMigrationId,
            IReadOnlyList<string> knownMigrationIds)
        {
            if (string.Equals(targetMigrationId, Task47ExpandMigrationId, StringComparison.Ordinal))
            {
                return TenantMigrationStage.Routine;
            }

            if (string.Equals(targetMigrationId, Task47FinalizeMigrationId, StringComparison.Ordinal))
            {
                return TenantMigrationStage.Task47Finalization;
            }

            var targetIndex = IndexOf(knownMigrationIds, targetMigrationId);
            var finalizeIndex = IndexOf(knownMigrationIds, Task47FinalizeMigrationId);
            return targetIndex > finalizeIndex && finalizeIndex >= 0
                ? TenantMigrationStage.Latest
                : null;
        }

        public static int IndexOf(IReadOnlyList<string> migrationIds, string migrationId)
        {
            for (var index = 0; index < migrationIds.Count; index++)
            {
                if (string.Equals(migrationIds[index], migrationId, StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return -1;
        }
    }
}
