using CafeHub.WebApi;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.RateLimiting;
using CafeHub.WebApi.Tenancy;
using CafeHub.WebApi.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CafeHub.UnitTests.RateLimiting
{
    public sealed class EndpointRateLimitPolicyTests
    {
        [Theory]
        [InlineData("POST", "api/v1/admin/auth/login")]
        [InlineData("POST", "api/v1/admin/auth/refresh")]
        [InlineData("POST", "api/v1/admin/auth/logout")]
        [InlineData("POST", "t/{slug}/api/v1/auth/login")]
        [InlineData("POST", "t/{slug}/api/v1/auth/refresh")]
        [InlineData("POST", "t/{slug}/api/v1/auth/logout")]
        [InlineData("POST", "api/v1/onboarding/requests")]
        [InlineData("POST", "api/v1/onboarding/requests/{id}/payments")]
        [InlineData("GET", "api/v1/onboarding/requests/{id}/status")]
        public async Task AuthEndpointsUseTheAdminAuthPolicy(string method, string route)
        {
            await using var app = CreateApp();

            AssertEffectivePolicy(app, method, route, AuthRateLimiting.PolicyName);
        }

        [Fact]
        public async Task GuestDiscoveryUsesItsStricterPolicy()
        {
            await using var app = CreateApp();

            AssertEffectivePolicy(
                app,
                "POST",
                "t/{slug}/api/v1/guest/qr/{code}/discovery",
                DiscoveryRateLimiting.PolicyName);
        }

        [Theory]
        [InlineData("GET", "t/{slug}/api/v1/guest/qr/{code}/menu")]
        [InlineData("GET", "t/{slug}/api/v1/guest/qr/{code}/payment-options")]
        [InlineData("POST", "t/{slug}/api/v1/guest/orders")]
        [InlineData("GET", "t/{slug}/api/v1/guest/qr/{**code}")]
        public async Task OtherControllerEndpointsKeepTheGlobalPolicy(string method, string route)
        {
            await using var app = CreateApp();

            AssertEffectivePolicy(app, method, route, GlobalRateLimiting.PolicyName);
        }

        [Fact]
        public async Task OrderHubRequiresOrdersViewAndTheGlobalPolicy()
        {
            await using var app = CreateApp();

            var endpoint = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Single(candidate => candidate.RoutePattern.RawText?.TrimStart('/') == "t/{slug}/hubs/orders");

            Assert.Equal(
                GlobalRateLimiting.PolicyName,
                endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName);
            Assert.Contains(
                endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>(),
                data => data.Policy == CafeHub.Application.Identity.TenantPermissions.OrdersView);
        }

        [Fact]
        public async Task InsightsHubRequiresInsightsViewAndTheGlobalPolicy()
        {
            await using var app = CreateApp();

            var endpoint = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Single(candidate => candidate.RoutePattern.RawText?.TrimStart('/') == "t/{slug}/hubs/insights");

            Assert.Equal(
                GlobalRateLimiting.PolicyName,
                endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName);
            Assert.Contains(
                endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>(),
                data => data.Policy == CafeHub.Application.Identity.TenantPermissions.InsightsView);
        }

        private static WebApplication CreateApp()
        {
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development,
            });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AuthRateLimitConfigurationKeys.PermitLimitPath] = "10",
                [AuthRateLimitConfigurationKeys.WindowSecondsPath] = "60",
                [GlobalRateLimitConfigurationKeys.PermitLimitPath] = "300",
                [GlobalRateLimitConfigurationKeys.WindowSecondsPath] = "60",
            });
            builder.Services.AddLogging();
            builder.Services.AddSingleton<IServer, NoNetworkServer>();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantAuthController).Assembly);
            builder.Services.AddProblemDetails();
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddTransportSecurity(builder.Configuration);
            builder.Services.AddAuthRateLimiting(builder.Configuration);
            builder.Services.AddGlobalRateLimiting(builder.Configuration);
            builder.Services.AddSignalR();
            var app = builder.Build();
            app.ConfigureTenantApi();
            return app;
        }

        private static void AssertEffectivePolicy(
            WebApplication app,
            string method,
            string route,
            string expected)
        {
            var endpoint = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Single(candidate =>
                    candidate.RoutePattern.RawText!.TrimStart('/') == route
                    && candidate.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method));
            var policies = endpoint.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>();
            Assert.NotEmpty(policies);
            Assert.All(policies, policy => Assert.Equal(expected, policy.PolicyName));
            Assert.Equal(
                expected,
                endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName);
        }

        private sealed class NoNetworkServer : IServer
        {
            public IFeatureCollection Features { get; } = new FeatureCollection();

            public Task StartAsync<TContext>(
                IHttpApplication<TContext> application,
                CancellationToken cancellationToken)
                where TContext : notnull => throw new NotSupportedException();

            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public void Dispose()
            {
            }
        }
    }
}
