using CafeHub.Application.Orders.Contracts;

namespace CafeHub.Application.Orders
{
    public sealed class OrderChangeQueue : IOrderChangeQueue
    {
        private readonly List<OrderChange> pending = [];

        public void Enqueue(OrderChange change)
        {
            ArgumentNullException.ThrowIfNull(change);
            pending.Add(change);
        }

        public IReadOnlyList<OrderChange> Drain()
        {
            var drained = pending.ToArray();
            pending.Clear();
            return drained;
        }

        public void Clear() => pending.Clear();
    }
}
