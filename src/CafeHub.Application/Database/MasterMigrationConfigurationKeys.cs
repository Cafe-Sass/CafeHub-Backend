namespace CafeHub.Application.Database
{
    public static class MasterMigrationConfigurationKeys
    {
        public const string SectionName = "Database";
        public const string ApplyOnStartupKey = "ApplyMasterMigrationsOnStartup";
        public const string ApplyOnStartupPath = $"{SectionName}:{ApplyOnStartupKey}";
    }
}
