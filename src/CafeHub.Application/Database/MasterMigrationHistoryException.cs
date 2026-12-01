namespace CafeHub.Application.Database
{
    public sealed class MasterMigrationHistoryException()
        : InvalidOperationException(MasterMigrationErrorCodes.HistoryInvalid)
    {
        public string ErrorCode => MasterMigrationErrorCodes.HistoryInvalid;
    }
}
