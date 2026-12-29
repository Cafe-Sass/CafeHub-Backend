using System.Text.Json;
using CafeHub.Application.PushNotifications;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class PushNotificationPayloadTests
    {
        private static readonly Guid OrderId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid BranchId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        [Fact]
        public void ThePayloadContainsOnlyTypeOrderIdAndBranchId()
        {
            var json = PushNotificationPayload.OrderSubmitted(OrderId, BranchId).Serialize();

            using var document = JsonDocument.Parse(json);
            var properties = document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name).ToArray();
            Assert.Equal(["branchId", "orderId", "type"], properties);
            Assert.Equal("order.submitted", document.RootElement.GetProperty("type").GetString());
            Assert.Equal(OrderId, document.RootElement.GetProperty("orderId").GetGuid());
            Assert.Equal(BranchId, document.RootElement.GetProperty("branchId").GetGuid());
        }

        [Fact]
        public void ThePayloadDoesNotCarryGuestNameTableItemsTotalsPaymentOrNotes()
        {
            var json = PushNotificationPayload.OrderSubmitted(OrderId, BranchId).Serialize();

            Assert.DoesNotContain("guest", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("table", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("item", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("total", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("payment", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("note", json, StringComparison.OrdinalIgnoreCase);
        }
    }
}
