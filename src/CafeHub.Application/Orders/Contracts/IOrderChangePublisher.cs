namespace CafeHub.Application.Orders.Contracts
{
    public interface IOrderChangePublisher
    {
        Task PublishAsync(OrderChange change, CancellationToken cancellationToken);
    }
}
