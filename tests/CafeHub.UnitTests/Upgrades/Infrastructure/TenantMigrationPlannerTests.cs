using CafeHub.Application.Provisioning;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Provisioning;

namespace CafeHub.UnitTests.Upgrades.Infrastructure
{
    public sealed class TenantMigrationPlannerTests
    {
        private const string Initial = "20261026020810_InitialTenantSchema";
        private const string Menu = "20261116122028_AddMenuProducts";
        private const string Expand = "20261117233117_ExpandTask47ProductRemediation";
        private const string Finalize = "20261117233501_FinalizeTask47ProductTagIdentity";
        private const string BranchAvailability = "20261122064404_AddBranchProductAvailability";
        private const string PromoBanners = "20261128205555_AddPromoBanners";

        private static readonly string[] Known =
        [
            Initial,
            Menu,
            Expand,
            Finalize,
            BranchAvailability,
            PromoBanners,
        ];

        [Fact]
        public void Plan_Provisioning_AppliesEveryMigrationOnAnEmptyDatabase()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Provisioning, PromoBanners, Known, []);

            Assert.True(plan.IsSuccess);
            Assert.Equal(PromoBanners, plan.Value!.TargetMigrationId);
            Assert.Equal(Known, plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Provisioning_ResumesFromAPartialHistory()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Provisioning,
                PromoBanners,
                Known,
                [Initial, Menu, Expand]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(PromoBanners, plan.Value!.TargetMigrationId);
            Assert.Equal([Finalize, BranchAvailability, PromoBanners], plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Provisioning_AtLatest_IsAClearNoOp()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Provisioning, PromoBanners, Known, Known);

            Assert.True(plan.IsSuccess);
            Assert.Empty(plan.Value!.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Routine_StopsAtExpand()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine, Expand, Known, [Initial, Menu]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(Expand, plan.Value!.TargetMigrationId);
            Assert.Equal([Expand], plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Routine_AtExpand_IsAClearNoOp()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine, Expand, Known, [Initial, Menu, Expand]);

            Assert.True(plan.IsSuccess);
            Assert.Empty(plan.Value!.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Routine_OnAFinalizedTenant_DoesNotDowngrade()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine,
                Expand,
                Known,
                [Initial, Menu, Expand, Finalize, BranchAvailability]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(Expand, plan.Value!.TargetMigrationId);
            Assert.Empty(plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Task47Finalization_AtExpand_AppliesTheFinalizer()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Task47Finalization,
                Finalize,
                Known,
                [Initial, Menu, Expand]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(Finalize, plan.Value!.TargetMigrationId);
            Assert.Equal([Finalize], plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Task47Finalization_BehindExpand_FailsClosed()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Task47Finalization,
                Finalize,
                Known,
                [Initial, Menu]);

            Assert.True(plan.IsFailure);
            Assert.Equal(TenantSchemaUpgradeFailureCodes.SchemaNotExpanded, plan.Error!.Code);
        }

        [Fact]
        public void Plan_Latest_AfterFinalization_AppliesThePostTask47Migrations()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Latest,
                PromoBanners,
                Known,
                [Initial, Menu, Expand, Finalize]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(PromoBanners, plan.Value!.TargetMigrationId);
            Assert.Equal([BranchAvailability, PromoBanners], plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Latest_AtExpand_AppliesTheFinalizerAndLaterMigrations()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Latest,
                PromoBanners,
                Known,
                [Initial, Menu, Expand]);

            Assert.True(plan.IsSuccess);
            Assert.Equal(PromoBanners, plan.Value!.TargetMigrationId);
            Assert.Equal([Finalize, BranchAvailability, PromoBanners], plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Latest_FromAnEmptyDatabase_AppliesEveryMigrationInOrder()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Latest,
                PromoBanners,
                Known,
                []);

            Assert.True(plan.IsSuccess);
            Assert.Equal(PromoBanners, plan.Value!.TargetMigrationId);
            Assert.Equal(Known, plan.Value.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Latest_FromAPreTask47State_AppliesEveryPendingMigrationInOrder()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Latest,
                PromoBanners,
                Known,
                [Initial, Menu]);

            Assert.True(plan.IsSuccess);
            Assert.Equal([Expand, Finalize, BranchAvailability, PromoBanners], plan.Value!.PendingMigrationIds);
        }

        [Fact]
        public void Plan_Latest_WhenAlreadyApplied_IsAClearNoOp()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Latest,
                PromoBanners,
                Known,
                [Initial, Menu, Expand, Finalize, BranchAvailability, PromoBanners]);

            Assert.True(plan.IsSuccess);
            Assert.Empty(plan.Value!.PendingMigrationIds);
        }

        [Fact]
        public void Plan_WithAGapInTheAppliedHistory_FailsClosed()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine,
                Expand,
                Known,
                [Initial, Expand]);

            Assert.True(plan.IsFailure);
            Assert.Equal(TenantSchemaUpgradeFailureCodes.InconsistentHistory, plan.Error!.Code);
        }

        [Fact]
        public void Plan_WithAnUnknownAppliedMigration_FailsClosed()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine,
                Expand,
                Known,
                [Initial, Menu, Expand, "20991231235959_Unknown"]);

            Assert.True(plan.IsFailure);
            Assert.Equal(TenantSchemaUpgradeFailureCodes.InconsistentHistory, plan.Error!.Code);
        }

        [Fact]
        public void Plan_WithAnUnapprovedTarget_FailsClosed()
        {
            var plan = TenantMigrationPlanner.Plan(
                TenantMigrationStage.Routine,
                BranchAvailability,
                Known,
                [Initial, Menu, Expand]);

            Assert.True(plan.IsFailure);
            Assert.Equal(TenantSchemaUpgradeFailureCodes.TargetNotApproved, plan.Error!.Code);
        }

        [Fact]
        public void ResolveStage_MapsOnlyTheApprovedTargets()
        {
            Assert.Equal(TenantMigrationStage.Routine,
                TenantMigrationTargets.ResolveStage(Expand, Known));
            Assert.Equal(TenantMigrationStage.Task47Finalization,
                TenantMigrationTargets.ResolveStage(Finalize, Known));
            Assert.Equal(TenantMigrationStage.Latest,
                TenantMigrationTargets.ResolveStage(PromoBanners, Known));
            Assert.Equal(TenantMigrationStage.Latest,
                TenantMigrationTargets.ResolveStage(BranchAvailability, Known));
            Assert.Null(TenantMigrationTargets.ResolveStage("unknown", Known));
        }
    }
}
