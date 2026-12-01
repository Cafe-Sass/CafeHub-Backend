namespace CafeHub.Application.Upgrades
{
    public sealed record TenantSchemaReconciliationCandidate(Guid TenantId, string? RecordedMigrationId);
}
