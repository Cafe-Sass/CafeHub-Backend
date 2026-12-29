using CafeHub.Domain.Tenants;

namespace CafeHub.Application.PushNotifications.Contracts
{
    public sealed record OrderPushNotification(
        Guid OrderId,
        Guid BranchId,
        IReadOnlyList<Guid> StationIds,
        bool HasUnroutedItems)
    {
        public static OrderPushNotification ForSubmittedOrder(Order order)
        {
            ArgumentNullException.ThrowIfNull(order);

            return new OrderPushNotification(
                order.Id,
                order.BranchId,
                [.. order.Items.Select(item => item.StationId).OfType<Guid>().Distinct()],
                order.Items.Any(item => item.StationId is null));
        }
    }
}
