namespace CafeHub.Application.Orders.Contracts
{
    public interface IOrderChangeQueue
    {
        void Enqueue(OrderChange change);

        IReadOnlyList<OrderChange> Drain();

        void Clear();
    }
}
