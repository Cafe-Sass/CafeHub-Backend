namespace CafeHub.Application.Orders.Contracts
{
    public sealed record OrderChangedEvent(
        Guid OrderId,
        Guid BranchId,
        string Change,
        string Status);
}
