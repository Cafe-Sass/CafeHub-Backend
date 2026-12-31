using CafeHub.Application.Identity;
using CafeHub.WebApi.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CafeHub.WebApi.Hubs
{
    [TenantAuthorize(TenantPermissions.InsightsView)]
    public sealed class InsightsHub : Hub
    {
        public override async Task OnConnectedAsync()
        {
            var httpContext = Context.GetHttpContext();
            var groups = httpContext is null
                ? null
                : await InsightsHubMembership.ResolveAsync(httpContext, Context.ConnectionAborted);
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
