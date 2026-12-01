namespace CafeHub.Application.Upgrades.Contracts
{
    public interface ITenantMigrationCatalog
    {
        string? GetLatestMigrationId();
    }
}
