namespace CafeHub.Application.Orders.Contracts
{
    public sealed record ExpiredOrder(
        Guid OrderId,
        Guid BranchId,
        IReadOnlyList<Guid> StationIds,
        bool HasUnroutedItems);
}
