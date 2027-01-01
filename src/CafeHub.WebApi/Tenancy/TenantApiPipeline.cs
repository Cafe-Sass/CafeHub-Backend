using CafeHub.Application.Identity;
using CafeHub.WebApi.Hubs;
using CafeHub.WebApi.RateLimiting;
using CafeHub.WebApi.Security;
using CafeHub.WebApi.Transport;
using Microsoft.AspNetCore.RateLimiting;

namespace CafeHub.WebApi.Tenancy
{
    internal static class TenantApiPipeline
    {
        internal static void ConfigureTenantApi(this WebApplication app)
        {
            app.UseRouting();
            app.UseMiddleware<TableQrResponseMiddleware>();
            app.UseExceptionHandler();
            app.UseTransportSecurity(app.Environment);
            app.UseRateLimiter();
            app.UseMiddleware<TenantResolutionMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers().Add(endpoint =>
            {
                if (!endpoint.Metadata.OfType<EnableRateLimitingAttribute>().Any())
                {
                    endpoint.Metadata.Add(new EnableRateLimitingAttribute(GlobalRateLimiting.PolicyName));
                }
            });
            app.MapHub<OrderHub>("/t/{slug}/hubs/orders")
                .RequireAuthorization(TenantPermissions.OrdersView)
                .RequireRateLimiting(GlobalRateLimiting.PolicyName);
            app.MapHub<InsightsHub>("/t/{slug}/hubs/insights")
                .RequireAuthorization(TenantPermissions.InsightsView)
                .RequireRateLimiting(GlobalRateLimiting.PolicyName);
        }
    }
}
