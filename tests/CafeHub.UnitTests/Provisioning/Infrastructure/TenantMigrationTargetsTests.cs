using System.Reflection;
using CafeHub.Application.Provisioning;
using CafeHub.Infrastructure.Persistence.Tenant;
using CafeHub.Infrastructure.Provisioning;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CafeHub.UnitTests.Provisioning.Infrastructure
{
    public sealed class TenantMigrationTargetsTests
    {
        private static string[] TenantMigrationIds()
        {
            return typeof(TenantDbContext).Assembly.GetTypes()
                .Where(type =>
                    type.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(TenantDbContext))
                .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id)
                .Where(id => id is not null)
                .Select(id => id!)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
        }

        [Fact]
        public void Provisioning_TargetsTheLastMigrationKnownToTheTenantAssembly()
        {
            var known = TenantMigrationIds();

            Assert.NotEmpty(known);
            Assert.Equal(known[^1], TenantMigrationTargets.ResolveTarget(TenantMigrationStage.Provisioning, known));
            Assert.Equal(known[^1], TenantMigrationTargets.ResolveTarget(TenantMigrationStage.Latest, known));
        }

        [Fact]
        public void Provisioning_PlansEveryMigrationOfTheTenantAssembly()
        {
            var known = TenantMigrationIds();

            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Provisioning,
                known[^1],
                known,
                []);

            Assert.True(plan.IsSuccess);
            Assert.Equal(known, plan.Value!.PendingMigrationIds);
        }

        [Fact]
        public void RoutineAndFinalization_KeepTheirApprovedTargets()
        {
            var known = TenantMigrationIds();

            Assert.Equal(
                "20261117233117_ExpandTask47ProductRemediation",
                TenantMigrationTargets.ResolveTarget(TenantMigrationStage.Routine, known));
            Assert.Equal(
                "20261117233501_FinalizeTask47ProductTagIdentity",
                TenantMigrationTargets.ResolveTarget(TenantMigrationStage.Task47Finalization, known));
        }
    }
}
