namespace CafeHub.Application.Upgrades
{
    public sealed class TenantSchemaReconciliationOptions
    {
        public bool Enabled { get; set; } = false;

        public int IntervalSeconds { get; set; } = 300;

        public int MaxRunsPerTick { get; set; } = 10;

        public TimeSpan Interval => TimeSpan.FromSeconds(IntervalSeconds);

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();

            if (IntervalSeconds < 30 || IntervalSeconds > 86400)
            {
                problems.Add($"{TenantSchemaReconciliationConfigurationKeys.SectionName}:{TenantSchemaReconciliationConfigurationKeys.IntervalSecondsKey} must be between 30 and 86400.");
            }

            if (MaxRunsPerTick < 1 || MaxRunsPerTick > 100)
            {
                problems.Add($"{TenantSchemaReconciliationConfigurationKeys.SectionName}:{TenantSchemaReconciliationConfigurationKeys.MaxRunsPerTickKey} must be between 1 and 100.");
            }

            return problems;
        }
    }
}
