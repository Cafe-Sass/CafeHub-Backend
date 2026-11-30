using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades.Commands;

namespace CafeHub.UnitTests.Upgrades.Application
{
    public sealed class QueueTenantSchemaUpgradeCommandValidatorTests
    {
        private readonly QueueTenantSchemaUpgradeCommandValidator _validator = new();

        [Theory]
        [InlineData(TenantMigrationStage.Routine)]
        [InlineData(TenantMigrationStage.Task47Finalization)]
        [InlineData(TenantMigrationStage.Latest)]
        public void Validate_AcceptsTheAdminStages(TenantMigrationStage stage)
        {
            var result = _validator.Validate(
                new QueueTenantSchemaUpgradeCommand(Guid.CreateVersion7(), stage));

            Assert.True(result.IsValid);
        }

        [Fact]
        public void Validate_RejectsTheProvisioningStage()
        {
            var result = _validator.Validate(
                new QueueTenantSchemaUpgradeCommand(
                    Guid.CreateVersion7(),
                    TenantMigrationStage.Provisioning));

            Assert.False(result.IsValid);
        }

        [Fact]
        public void Validate_RejectsAnUndefinedStage()
        {
            var result = _validator.Validate(
                new QueueTenantSchemaUpgradeCommand(Guid.CreateVersion7(), (TenantMigrationStage)99));

            Assert.False(result.IsValid);
        }

        [Fact]
        public void Validate_RejectsAnEmptyTenantKey()
        {
            var result = _validator.Validate(
                new QueueTenantSchemaUpgradeCommand(Guid.Empty, TenantMigrationStage.Routine));

            Assert.False(result.IsValid);
        }
    }
}
