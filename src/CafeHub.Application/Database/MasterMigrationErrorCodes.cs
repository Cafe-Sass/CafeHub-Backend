namespace CafeHub.Application.Database
{
    public static class MasterMigrationErrorCodes
    {
        public const string ConnectionMissing = "Database.MasterMigrationConnectionMissing";
        public const string ApplyFailed = "Database.MasterMigrationFailed";
        public const string HistoryInvalid = "Database.MasterMigrationHistoryInvalid";
    }
}
