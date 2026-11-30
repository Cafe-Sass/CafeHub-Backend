using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades.DTOs;

namespace CafeHub.Application.Upgrades.Commands
{
    public sealed record QueueTenantSchemaUpgradeCommand(
        Guid TenantKey,
        TenantMigrationStage Stage = TenantMigrationStage.Routine)
        : ICommand<TenantSchemaUpgradeResponse>, IMasterTransactionalCommand;
}
