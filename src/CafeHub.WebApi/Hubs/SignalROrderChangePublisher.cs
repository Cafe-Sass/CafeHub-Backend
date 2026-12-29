using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.Tenancy;
using Microsoft.AspNetCore.SignalR;

namespace CafeHub.WebApi.Hubs
{
    public sealed class SignalROrderChangePublisher(
        IHubContext<OrderHub> hubContext,
        ITenantContextAccessor tenantContextAccessor) : IOrderChangePublisher
    {
        public async Task PublishAsync(OrderChange change, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(change);

            var tenantId = tenantContextAccessor.GetRequired().TenantId;
            var groups = OrderHubGroups.ForChange(tenantId, change);
            var notification = new OrderChangedEvent(
                change.OrderId,
                change.BranchId,
                change.Kind.ToString(),
                change.Status);

            await hubContext.Clients.Groups(groups).SendAsync("OrderChanged", notification, cancellationToken);
        }
    }
}
