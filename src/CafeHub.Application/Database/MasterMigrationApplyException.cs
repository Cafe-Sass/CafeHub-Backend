namespace CafeHub.Application.Database
{
    public sealed class MasterMigrationApplyException(string migrationId)
        : InvalidOperationException(MasterMigrationErrorCodes.ApplyFailed)
    {
        public string ErrorCode => MasterMigrationErrorCodes.ApplyFailed;

        public string MigrationId { get; } = migrationId;
    }
}
