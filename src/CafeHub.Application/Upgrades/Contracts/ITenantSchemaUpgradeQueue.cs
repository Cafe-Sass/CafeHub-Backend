using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Upgrades.Contracts
{
    public interface ITenantSchemaUpgradeQueue
    {
        Task<Result<TenantSchemaUpgradeRun>> QueueAsync(
            Guid tenantId,
            Guid? requestedBy,
            TenantMigrationStage stage,
            CancellationToken cancellationToken);
    }
}
