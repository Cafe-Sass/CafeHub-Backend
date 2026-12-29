using CafeHub.Application.PushNotifications.Contracts;

namespace CafeHub.UnitTests.PushNotifications
{
    internal sealed class RecordingOrderPushQueue : IOrderPushQueue
    {
        public List<OrderPushNotification> Enqueued { get; } = [];

        public void Enqueue(OrderPushNotification notification) => Enqueued.Add(notification);

        public IReadOnlyList<OrderPushNotification> Drain()
        {
            var drained = Enqueued.ToArray();
            Enqueued.Clear();
            return drained;
        }

        public void Clear() => Enqueued.Clear();
    }
}
