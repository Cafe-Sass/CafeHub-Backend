using CafeHub.Application.Upgrades.Contracts;
using CafeHub.Infrastructure.Persistence.Tenant;
using CafeHub.Infrastructure.Provisioning;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Upgrades
{
    internal sealed class TenantMigrationCatalog : ITenantMigrationCatalog
    {
        private readonly TenantSchemaInitializerOptions _options;

        public TenantMigrationCatalog(TenantSchemaInitializerOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public string? GetLatestMigrationId()
        {
            var contextOptions = new DbContextOptionsBuilder<TenantDbContext>()
                .UseNpgsql(_options.AdminConnectionString)
                .Options;

            using var context = new TenantDbContext(contextOptions);
            return context.Database.GetMigrations().LastOrDefault();
        }
    }
}
