using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Metrics;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Orders.Commands
{
    public sealed class ExpireStaleOrdersCommandHandler(
        IOrderExpiryStore expiryStore,
        TimeProvider timeProvider,
        IApplicationMetrics metrics,
        IOrderChangeQueue? changes = null)
        : ICommandHandler<ExpireStaleOrdersCommand, IReadOnlyList<Guid>>
    {
        public async Task<Result<IReadOnlyList<Guid>>> Handle(
            ExpireStaleOrdersCommand command,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var expired = await expiryStore.ExpireStaleOrdersAsync(
                command.BranchId,
                command.OrderId,
                timeProvider.GetUtcNow(),
                cancellationToken);

            metrics.OrdersExpired(expired.Count);

            foreach (var order in expired)
            {
                changes?.Enqueue(new OrderChange(
                    order.OrderId,
                    order.BranchId,
                    OrderChangeKind.Expired,
                    OrderStatus.Expired.ToString(),
                    order.StationIds,
                    order.HasUnroutedItems));
            }

            return Result.Success<IReadOnlyList<Guid>>([.. expired.Select(order => order.OrderId)]);
        }
    }
}
