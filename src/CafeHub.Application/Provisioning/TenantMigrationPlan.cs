namespace CafeHub.Application.Provisioning
{
    public sealed record TenantMigrationPlan(
        TenantMigrationStage Stage,
        string TargetMigrationId,
        IReadOnlyList<string> PendingMigrationIds);
}
