namespace CafeHub.Domain.Tenants
{
    public static class TenantSchemaUpgradeFailureCodes
    {
        public const string TenantNotReady = "Upgrade.TenantNotReady";

        public const string ConnectionFailed = "Upgrade.ConnectionFailed";

        public const string MigrationFailed = "Upgrade.MigrationFailed";

        public const string InconsistentHistory = "Upgrade.InconsistentHistory";

        public const string SchemaNotExpanded = "Upgrade.SchemaNotExpanded";

        public const string FinalizationRequired = "Upgrade.FinalizationRequired";

        public const string TargetNotApproved = "Upgrade.TargetNotApproved";

        public const string AppliedMigrationUnknown = "Upgrade.AppliedMigrationUnknown";

        public const string Unexpected = "Upgrade.Unexpected";

        private static readonly HashSet<string> Codes = new(
            new[]
            {
                TenantNotReady,
                ConnectionFailed,
                MigrationFailed,
                InconsistentHistory,
                SchemaNotExpanded,
                FinalizationRequired,
                TargetNotApproved,
                AppliedMigrationUnknown,
                Unexpected,
            },
            StringComparer.Ordinal);

        public static IReadOnlyCollection<string> All => Codes;

        public static bool IsDefined(string? code)
        {
            return code is not null && Codes.Contains(code);
        }
    }
}
