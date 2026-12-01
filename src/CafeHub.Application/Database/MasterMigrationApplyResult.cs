namespace CafeHub.Application.Database
{
    public sealed record MasterMigrationApplyResult(
        int PendingCount,
        int AppliedCount,
        string? FinalMigrationId);
}
