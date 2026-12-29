namespace CafeHub.Application.PushNotifications.Contracts
{
    public interface IOrderPushQueue
    {
        void Enqueue(OrderPushNotification notification);

        IReadOnlyList<OrderPushNotification> Drain();

        void Clear();
    }
}
