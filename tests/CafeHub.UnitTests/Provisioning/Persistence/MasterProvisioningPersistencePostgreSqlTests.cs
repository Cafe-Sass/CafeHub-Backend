using CafeHub.Application.Provisioning;
using CafeHub.Domain.Tenants;
using CafeHub.Domain.Tenants.Credentials;
using CafeHub.Infrastructure.Persistence.Master;
using CafeHub.Infrastructure.Persistence.Master.Onboarding;
using CafeHub.Infrastructure.Persistence.Tenant;
using CafeHub.Infrastructure.Provisioning;
using CafeHub.UnitTests.Menu.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Provisioning.Persistence
{
    public sealed class MasterProvisioningPersistencePostgreSqlTests
    {
        [Task47PostgreSqlFact]
        public async Task TenantDatabaseAddedEntityBecomesQueryableAfterExplicitMasterCommit()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            var options = new DbContextOptionsBuilder<MasterDbContext>()
                .UseNpgsql(database.ConnectionString)
                .Options;
            await using var context = new MasterDbContext(options);

            await context.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE tenant_databases (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    secret_reference text NOT NULL,
                    status text NOT NULL,
                    schema_migration_id text NULL,
                    created_at timestamptz NOT NULL,
                    updated_at timestamptz NOT NULL,
                    created_by uuid NULL,
                    updated_by uuid NULL
                )
                """);

            var store = new TenantDatabaseStore(context);
            var unitOfWork = new MasterUnitOfWork(context);
            var firstTenantId = Guid.CreateVersion7();
            await store.AddAsync(CreateTenantDatabase(firstTenantId), CancellationToken.None);

            Assert.Null(await store.FindByTenantIdAsync(firstTenantId, CancellationToken.None));

            await unitOfWork.BeginTransactionAsync(CancellationToken.None);
            await unitOfWork.CommitTransactionAsync(CancellationToken.None);
            context.ChangeTracker.Clear();

            Assert.NotNull(await store.FindByTenantIdAsync(firstTenantId, CancellationToken.None));

            var secondTenantId = Guid.CreateVersion7();
            await store.AddAsync(CreateTenantDatabase(secondTenantId), CancellationToken.None);
            await unitOfWork.BeginTransactionAsync(CancellationToken.None);
            await unitOfWork.CommitTransactionAsync(CancellationToken.None);
            context.ChangeTracker.Clear();

            Assert.Equal(2, await context.TenantDatabases.CountAsync());
        }

        [Task47PostgreSqlFact]
        public async Task ExistingTenantDatabaseMigrationsAndBootstrapSeedingAreIdempotent()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            var options = new TenantSchemaInitializerOptions
            {
                AdminConnectionString = database.ConnectionString,
            };
            var migrationApplicator = new NpgsqlTenantMigrationApplicator(options);
            var firstMigration = await migrationApplicator.ApplyAsync(
                database.Name,
                TenantMigrationStage.Provisioning,
                CancellationToken.None);
            var secondMigration = await migrationApplicator.ApplyAsync(
                database.Name,
                TenantMigrationStage.Provisioning,
                CancellationToken.None);
            Assert.True(firstMigration.IsSuccess);
            Assert.True(secondMigration.IsSuccess);

            var seeder = new TenantSeeder(
                options,
                TimeProvider.System,
                NullLogger<TenantSeeder>.Instance);
            var seedData = CreateTenantSeedData(database.Name);
            await seeder.SeedAsync(seedData, CancellationToken.None);
            await seeder.SeedAsync(seedData, CancellationToken.None);

            var tenantOptions = new DbContextOptionsBuilder<TenantDbContext>()
                .UseNpgsql(database.ConnectionString)
                .Options;
            await using var context = new TenantDbContext(tenantOptions);
            Assert.Equal(
                context.Database.GetMigrations().Count(),
                (await context.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Single(await context.TenantUsers.ToListAsync());
            Assert.Single(await context.TenantRoles.ToListAsync());
            Assert.Single(await context.TenantUserRoles.ToListAsync());
            Assert.Single(await context.CafeSettings.ToListAsync());
            var readiness = Assert.Single(await context.ProductRoutingReadiness.ToListAsync());
            Assert.True(readiness.Singleton);
            Assert.Single(await context.TenantAuditRecords
                .Where(audit => audit.ActionCode == "tenant.provisioned.seeded")
                .ToListAsync());
        }

        private static TenantDatabase CreateTenantDatabase(Guid tenantId) =>
            TenantDatabase.Create(
                Guid.CreateVersion7(),
                tenantId,
                TenantDatabaseCredentialReference.CreateV1(tenantId),
                TenantDatabaseStatus.Provisioned,
                DateTimeOffset.UtcNow);

        private static TenantSeedData CreateTenantSeedData(string databaseName) =>
            new(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                "owner@example.test",
                "Fixture Owner",
                null,
                "fixture-password-hash",
                "Fixture Cafe",
                "UTC",
                Guid.CreateVersion7().ToString("N"),
                Guid.CreateVersion7().ToString("N"),
                "fixture-owner",
                "FIXTURE-OWNER",
                databaseName);
    }
}
