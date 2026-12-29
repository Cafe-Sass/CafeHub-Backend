using CafeHub.Application.Identity;
using CafeHub.WebApi.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CafeHub.WebApi.Hubs
{
    [TenantAuthorize(TenantPermissions.OrdersView)]
    public sealed class OrderHub : Hub
    {
        public override async Task OnConnectedAsync()
        {
            var httpContext = Context.GetHttpContext();
            var groups = httpContext is null
                ? null
                : await OrderHubMembership.ResolveAsync(httpContext, Context.ConnectionAborted);
            if (groups is null)
            {
                Context.Abort();
                return;
            }

            foreach (var group in groups)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
            }

            await base.OnConnectedAsync();
        }
    }
}
