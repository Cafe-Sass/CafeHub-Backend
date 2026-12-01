using CafeHub.Infrastructure.Persistence.Master;
using CafeHub.Infrastructure.Persistence.Master.Upgrades;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.UnitTests.Upgrades.Persistence
{
    public sealed class TenantSchemaReconciliationStoreTests
    {
        [Fact]
        public void BuildCandidatesQuery_FiltersActiveProvisionedOutdatedTenantsWithoutOpenRuns()
        {
            var options = new DbContextOptionsBuilder<MasterDbContext>()
                .UseNpgsql("Host=192.0.2.1;Database=unit-test;Timeout=1")
                .Options;
            using var context = new MasterDbContext(options);
            var store = new TenantSchemaReconciliationStore(context);

            var sql = store.BuildCandidatesQuery(
                "20261128205555_AddPromoBanners",
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                5).ToQueryString();

            Assert.Contains("tenants", sql, StringComparison.Ordinal);
            Assert.Contains("lifecycle_status", sql, StringComparison.Ordinal);
            Assert.Contains("tenant_databases", sql, StringComparison.Ordinal);
            Assert.Contains("schema_migration_id", sql, StringComparison.Ordinal);
            Assert.Contains("tenant_schema_upgrade_runs", sql, StringComparison.Ordinal);
            Assert.Contains("finished_at", sql, StringComparison.Ordinal);
            Assert.Contains("EXISTS", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
        }
    }
}
