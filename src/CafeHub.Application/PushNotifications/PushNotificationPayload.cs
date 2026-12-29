using System.Text.Json;

namespace CafeHub.Application.PushNotifications
{
    public sealed record PushNotificationPayload(string Type, Guid OrderId, Guid BranchId)
    {
        private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

        public static PushNotificationPayload OrderSubmitted(Guid orderId, Guid branchId) =>
            new(PushNotificationTypes.OrderSubmitted, orderId, branchId);

        public string Serialize() => JsonSerializer.Serialize(this, SerializerOptions);
    }
}
