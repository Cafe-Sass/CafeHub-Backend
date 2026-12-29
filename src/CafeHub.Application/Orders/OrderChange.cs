using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Orders
{
    public enum OrderChangeKind
    {
        Submitted,
        Accepted,
        Rejected,
        Expired,
    }

    public sealed record OrderChange(
        Guid OrderId,
        Guid BranchId,
        OrderChangeKind Kind,
        string Status,
        IReadOnlyList<Guid> StationIds,
        bool HasUnroutedItems)
    {
        public static OrderChange ForOrder(Order order, OrderChangeKind kind)
        {
            ArgumentNullException.ThrowIfNull(order);

            return new OrderChange(
                order.Id,
                order.BranchId,
                kind,
                order.Status.ToString(),
                [.. order.Items.Select(item => item.StationId).OfType<Guid>().Distinct()],
                order.Items.Any(item => item.StationId is null));
        }
    }
}
