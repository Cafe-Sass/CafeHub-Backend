using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Audit;

namespace CafeHub.UnitTests.Menu.Persistence
{
    public sealed class MenuImportAuditTests
    {
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Applied_RecordsTheStatusAndTheCreatedCounts()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "media-key", ActorId, Now);
            session.MarkExtracted(Now);
            session.Apply(ActorId, 2, 5, Now);

            var changes = MenuImportAuditChanges.Applied(session);
            var snapshot = TenantAuditSnapshotSerializer.Create("menu_import_sessions", changes).Value;

            Assert.Contains(changes.Fields, field =>
                field.Name == nameof(MenuImportSession.Status) && field.Before == "Extracted" && field.After == "Applied");
            Assert.Contains(changes.Fields, field =>
                field.Name == nameof(MenuImportSession.CreatedCategoryCount) && field.After == "2");
            Assert.Contains(changes.Fields, field =>
                field.Name == nameof(MenuImportSession.CreatedProductCount) && field.After == "5");
            Assert.Contains("\"Status\":\"Applied\"", snapshot.AfterState);
            Assert.Contains("\"CreatedProductCount\":\"5\"", snapshot.AfterState);
        }
    }
}
