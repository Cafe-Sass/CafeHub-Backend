using CafeHub.Application.Provisioning;

namespace CafeHub.Application.Upgrades
{
    public sealed record ClaimedTenantSchemaUpgradeRun(Guid RunId, Guid TenantId)
    {
        public LeaseHeartbeat? Lease { get; init; }
    }
}
