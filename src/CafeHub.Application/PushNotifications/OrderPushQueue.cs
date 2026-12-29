using CafeHub.Application.PushNotifications.Contracts;

namespace CafeHub.Application.PushNotifications
{
    public sealed class OrderPushQueue : IOrderPushQueue
    {
        private readonly List<OrderPushNotification> pending = [];

        public void Enqueue(OrderPushNotification notification)
        {
            ArgumentNullException.ThrowIfNull(notification);
            pending.Add(notification);
        }

        public IReadOnlyList<OrderPushNotification> Drain()
        {
            var drained = pending.ToArray();
            pending.Clear();
            return drained;
        }

        public void Clear() => pending.Clear();
    }
}
