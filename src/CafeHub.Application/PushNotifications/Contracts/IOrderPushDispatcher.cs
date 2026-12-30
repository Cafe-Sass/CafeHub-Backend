namespace CafeHub.Application.PushNotifications.Contracts
{
    public interface IOrderPushDispatcher
    {
        bool TryEnqueue(OrderPushDelivery delivery);

        IAsyncEnumerable<OrderPushDelivery> ReadAllAsync(CancellationToken cancellationToken);
    }
}
