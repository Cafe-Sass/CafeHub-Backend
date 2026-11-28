using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Audit;

namespace CafeHub.UnitTests.CafeProfile.Persistence
{
    public sealed class CafeLogoAuditTests
    {
        [Fact]
        public void LogoUpdate_RecordsOnlyThatTheLogoChanged()
        {
            var changes = TenantAuditChangeSets.CafeLogoUpdate("tenants/a/old", "tenants/a/new");
            var snapshot = TenantAuditSnapshotSerializer.Create("cafe_settings", changes).Value;

            var field = Assert.Single(changes.Fields);
            Assert.Equal("Logo", field.Name);
            Assert.Equal("present", field.Before);
            Assert.Equal("changed", field.After);
            Assert.DoesNotContain("tenants/a/old", snapshot.BeforeState);
            Assert.DoesNotContain("tenants/a/new", snapshot.AfterState);
        }

        [Fact]
        public void LogoUpdate_WithNoPreviousLogo_RecordsNoneToChanged()
        {
            var field = Assert.Single(TenantAuditChangeSets.CafeLogoUpdate(null, "tenants/a/new").Fields);

            Assert.Equal("none", field.Before);
            Assert.Equal("changed", field.After);
        }
    }
}
