using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Audit;

namespace CafeHub.UnitTests.Promotions.Persistence
{
    public sealed class PromoBannerAuditTests
    {
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Created_RecordsTheVisibleFieldsWithoutTheImageKey()
        {
            var banner = Banner("tenants/a/secret-image-key");

            var changes = PromoBannerAuditChanges.Created(banner);
            var snapshot = TenantAuditSnapshotSerializer.Create("promo_banners", changes).Value;

            Assert.Contains(changes.Fields, field => field.Name == "Title" && field.After == "Offer");
            Assert.Contains(changes.Fields, field => field.Name == "Text" && field.After == "Half price");
            Assert.Contains(changes.Fields, field => field.Name == "Image" && field.After == "present");
            Assert.Contains(changes.Fields, field => field.Name == "Status" && field.After == "Active");
            Assert.DoesNotContain("secret-image-key", snapshot.AfterState);
        }

        [Fact]
        public void Updated_RecordsOnlyTheFieldsThatChanged()
        {
            var banner = Banner("tenants/a/image");
            var before = PromoBannerAuditValues.From(banner);
            banner.Update("New offer", "New text", Now.AddDays(1), Now.AddDays(2), Now.AddMinutes(1), ActorId);

            var changes = PromoBannerAuditChanges.Updated(before, banner);
            var snapshot = TenantAuditSnapshotSerializer.Create("promo_banners", changes).Value;

            Assert.Contains(changes.Fields, field => field.Name == "Title" && field.After == "New offer");
            Assert.Contains(changes.Fields, field => field.Name == "Text" && field.After == "New text");
            Assert.Contains("\"StartsAt\"", snapshot.AfterState);
        }

        [Fact]
        public void StatusAndReorder_RecordTheirSingleChangedField()
        {
            var banner = Banner("tenants/a/image");
            banner.ChangeStatus(PromoBannerStatus.Inactive, Now, ActorId);
            var status = Assert.Single(PromoBannerAuditChanges.StatusChanged(PromoBannerStatus.Active, banner).Fields);
            banner.SetSortOrder(3, Now, ActorId);
            var order = Assert.Single(PromoBannerAuditChanges.Reordered(0, banner).Fields);

            Assert.Equal(("Status", "Active", "Inactive"), (status.Name, status.Before, status.After));
            Assert.Equal(("SortOrder", "0", "3"), (order.Name, order.Before, order.After));
        }

        private static PromoBanner Banner(string imageKey) => PromoBanner.Create(
            Guid.NewGuid(), "Offer", "Half price", imageKey, null, null, 0, Now, ActorId);
    }
}
