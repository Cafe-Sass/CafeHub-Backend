namespace CafeHub.Application.PushNotifications.Contracts
{
    public sealed record OrderPushDelivery(
        Guid TenantId,
        Guid OrderId,
        Guid BranchId,
        IReadOnlyList<Guid> StationIds,
        bool HasUnroutedItems);
}
