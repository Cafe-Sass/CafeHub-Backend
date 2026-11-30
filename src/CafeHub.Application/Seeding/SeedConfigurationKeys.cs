namespace CafeHub.Application.Seeding
{
    public static class SeedConfigurationKeys
    {
        public const string SectionName = "Seed";
        public const string EnabledKey = "Enabled";
        public const string AllowInProductionKey = "AllowInProduction";
        public const string AllowedDatabaseHostsKey = "AllowedDatabaseHosts";
        public const string DemoPasswordKey = "DemoPassword";
        public const string ProfileKey = "Profile";
        public const string ProvisioningTimeoutSecondsKey = "ProvisioningTimeoutSeconds";

        public const string EnabledPath = $"{SectionName}:{EnabledKey}";
        public const string AllowInProductionPath = $"{SectionName}:{AllowInProductionKey}";
        public const string AllowedDatabaseHostsPath = $"{SectionName}:{AllowedDatabaseHostsKey}";
        public const string DemoPasswordPath = $"{SectionName}:{DemoPasswordKey}";
        public const string ProfilePath = $"{SectionName}:{ProfileKey}";
        public const string ProvisioningTimeoutSecondsPath =
            $"{SectionName}:{ProvisioningTimeoutSecondsKey}";

        public const int DefaultProvisioningTimeoutSeconds = 60;
        public const string ProvisioningWorkerEnabledPath = "Provisioning:Worker:Enabled";
        public const string PublicAppBaseUrlKey = "Public:AppBaseUrl";

        public const string SmallProfile = "Small";
        public const string ProductionEnvironmentName = "Production";

        public static IReadOnlyList<string> DefaultAllowedDatabaseHosts { get; } =
        [
            "localhost",
            "127.0.0.1",
            "postgres",
            "host.docker.internal",
        ];
    }
}
