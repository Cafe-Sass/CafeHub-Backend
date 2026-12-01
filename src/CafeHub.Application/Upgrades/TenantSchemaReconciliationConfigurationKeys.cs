namespace CafeHub.Application.Upgrades
{
    public static class TenantSchemaReconciliationConfigurationKeys
    {
        public const string SectionName = "Upgrades:SchemaReconciliation";

        public const string EnabledKey = "Enabled";
        public const string IntervalSecondsKey = "IntervalSeconds";
        public const string MaxRunsPerTickKey = "MaxRunsPerTick";
    }
}
