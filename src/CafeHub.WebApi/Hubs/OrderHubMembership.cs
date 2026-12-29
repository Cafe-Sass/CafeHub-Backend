using System.Security.Claims;
using CafeHub.Application.Identity;
using CafeHub.Application.Stations.Contracts;
using CafeHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.WebApi.Hubs
{
    public static class OrderHubMembership
    {
        public static async Task<IReadOnlyList<string>?> ResolveAsync(
            HttpContext httpContext,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(httpContext);

            if (!Guid.TryParse(httpContext.User.FindFirst("sub")?.Value, out var userId)
                || httpContext.Items[typeof(TenantAccountAccess)] is not TenantAccountAccess account)
            {
                return null;
            }

            Guid tenantId;
            try
            {
                var tenantContext = httpContext.RequestServices.GetRequiredService<ITenantContextAccessor>().GetRequired();
                if (!tenantContext.IsActive)
                {
                    return null;
                }

                tenantId = tenantContext.TenantId;
            }
            catch (TenantIsolationException)
            {
                return null;
            }

            var scope = TenantBranchScope.Resolve(account);
            if (scope.IsFailure)
            {
                return null;
            }

            IReadOnlyList<Guid>? visibleStationIds = null;
            if (account.IsStaff)
            {
                var permissions = await httpContext.RequestServices.GetRequiredService<ITenantPermissionReader>()
                    .ReadAsync(userId, cancellationToken, account.BranchId);
                if (!permissions.Contains(TenantPermissions.OrdersView, StringComparer.Ordinal))
                {
                    return null;
                }

                visibleStationIds = await httpContext.RequestServices.GetRequiredService<IStationScope>()
                    .GetVisibleStationIdsAsync(userId, cancellationToken);
            }

            return OrderHubGroups.ForConnection(tenantId, account, scope.Value, visibleStationIds);
        }
    }
}
