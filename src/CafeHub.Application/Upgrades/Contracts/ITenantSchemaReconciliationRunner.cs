namespace CafeHub.Application.Upgrades.Contracts
{
    public interface ITenantSchemaReconciliationRunner
    {
        Task RunOnceAsync(CancellationToken cancellationToken);
    }
}
