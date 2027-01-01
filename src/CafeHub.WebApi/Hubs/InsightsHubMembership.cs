using CafeHub.Application.Identity;
using CafeHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.WebApi.Hubs
{
    public static class InsightsHubMembership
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

            if (account.IsStaff)
            {
                var permissions = await httpContext.RequestServices.GetRequiredService<ITenantPermissionReader>()
                    .ReadAsync(userId, cancellationToken, account.BranchId);
                if (!permissions.Contains(TenantPermissions.InsightsView, StringComparer.Ordinal))
                {
                    return null;
                }
            }

            return InsightsHubGroups.ForConnection(tenantId, account, scope.Value);
        }
    }
}
