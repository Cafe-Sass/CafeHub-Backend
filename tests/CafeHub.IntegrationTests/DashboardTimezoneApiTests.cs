using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using CafeHub.Application.Tenancy;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class DashboardTimezoneApiTests(CafeHubAppFixture fixture)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        [Fact]
        public async Task AfricaCairoDashboardEndpointsUseCafeLocalMidnightBoundaries()
        {
            var tenant = fixture.Tenants[0];
            var label = "TzMid" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var client = await CriticalFlowScenario.LoginAsync(fixture, tenant);
            var orderId = await SubmitAcceptedOrderAsync(flow, label, quantity: 2);
            var acceptedAt = new DateTimeOffset(2026, 1, 10, 0, 10, 0, TimeSpan.FromHours(2)).ToUniversalTime();
            await SetOrderTimesAsync(
                tenant.Slug,
                orderId,
                acceptedAt.AddMinutes(-5),
                acceptedAt);
            await SetCafeTimezoneAsync(tenant.Slug, "Africa/Cairo");
            try
            {
                await AssertDashboardEndpointsAsync(
                    client,
                    tenant.Slug,
                    flow.BranchId,
                    new DateOnly(2026, 1, 10),
                    new DateOnly(2026, 1, 11),
                    flow.Price * 2,
                    expectedOrders: 1);
                await AssertDashboardEndpointsAsync(
                    client,
                    tenant.Slug,
                    flow.BranchId,
                    new DateOnly(2026, 1, 9),
                    new DateOnly(2026, 1, 10),
                    0m,
                    expectedOrders: 0);
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        [Fact]
        public async Task AfricaCairoDashboardEndpointsHandleDstTransitionDay()
        {
            var tenant = fixture.Tenants[0];
            var label = "TzDst" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var client = await CriticalFlowScenario.LoginAsync(fixture, tenant);
            var orderId = await SubmitAcceptedOrderAsync(flow, label, quantity: 1);
            var acceptedAt = new DateTimeOffset(2026, 4, 24, 1, 10, 0, TimeSpan.FromHours(3)).ToUniversalTime();
            await SetOrderTimesAsync(
                tenant.Slug,
                orderId,
                acceptedAt.AddMinutes(-5),
                acceptedAt);
            await SetCafeTimezoneAsync(tenant.Slug, "Africa/Cairo");
            try
            {
                await AssertDashboardEndpointsAsync(
                    client,
                    tenant.Slug,
                    flow.BranchId,
                    new DateOnly(2026, 4, 24),
                    new DateOnly(2026, 4, 25),
                    flow.Price,
                    expectedOrders: 1);
                await AssertDashboardEndpointsAsync(
                    client,
                    tenant.Slug,
                    flow.BranchId,
                    new DateOnly(2026, 4, 23),
                    new DateOnly(2026, 4, 24),
                    0m,
                    expectedOrders: 0);
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        private static async Task AssertDashboardEndpointsAsync(
            HttpClient client,
            string slug,
            Guid branchId,
            DateOnly from,
            DateOnly to,
            decimal expectedSales,
            int expectedOrders)
        {
            var query = $"from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&branchId={branchId}";

            using var dashboardResponse = await client.GetAsync(
                $"/t/{slug}/api/v1/dashboard?{query}");
            var dashboard = await ReadAsync<DashboardResponseDto>(
                dashboardResponse,
                HttpStatusCode.OK);
            Assert.Equal(expectedSales, dashboard.Metrics.Sales);
            Assert.Equal(expectedOrders, dashboard.Metrics.Orders);

            using var metricResponse = await client.GetAsync(
                $"/t/{slug}/api/v1/dashboard/sales?{query}");
            var metric = await ReadAsync<DashboardMetricDto>(metricResponse, HttpStatusCode.OK);
            Assert.Equal(expectedSales, metric.Value.GetDecimal());

            using var leakageResponse = await client.GetAsync(
                $"/t/{slug}/api/v1/dashboard/leakage?{query}");
            var leakage = await ReadAsync<DashboardLeakageDto>(leakageResponse, HttpStatusCode.OK);
            Assert.All(leakage.Signals, signal => Assert.Equal(0, signal.Count));

            using var insightsResponse = await client.GetAsync(
                $"/t/{slug}/api/v1/insights?{query}");
            var insights = await ReadAsync<InsightsDto>(insightsResponse, HttpStatusCode.OK);
            Assert.False(string.IsNullOrWhiteSpace(insights.Source));
        }

        private static async Task<Guid> SubmitAcceptedOrderAsync(
            CriticalFlowScenario flow,
            string label,
            int quantity)
        {
            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(quantity),
                CriticalFlowScenario.NewKey($"tz-{label}"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync(
                $"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            using var acceptedResponse = await flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null);
            await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.DecisionDto>(
                acceptedResponse,
                HttpStatusCode.OK);
            return feedItem.Id;
        }

        private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expectedStatus)
            {
                throw new InvalidOperationException(
                    $"Expected HTTP {(int)expectedStatus} but received {(int)response.StatusCode}: {body}");
            }

            return JsonSerializer.Deserialize<T>(body, JsonOptions)
                ?? throw new InvalidOperationException($"The response for {typeof(T).Name} was empty.");
        }

        private async Task SetOrderTimesAsync(
            string slug,
            Guid orderId,
            DateTimeOffset submittedAt,
            DateTimeOffset respondedAt)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.Orders
                .Where(order => order.Id == orderId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(order => order.SubmittedAt, submittedAt)
                    .SetProperty(order => order.ResponseDeadline, submittedAt.AddMinutes(60))
                    .SetProperty(order => order.RespondedAt, respondedAt)
                    .SetProperty(order => order.UpdatedAt, respondedAt));
        }

        private async Task SetCafeTimezoneAsync(string slug, string timezone)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.CafeSettings
                .ExecuteUpdateAsync(setters => setters.SetProperty(settings => settings.Timezone, timezone));
        }

        private static async Task<TenantDbContext> CreateTenantDbContextAsync(IServiceProvider services, string slug)
        {
            var resolved = await services.GetRequiredService<ITenantResolver>().ResolveAsync(slug, CancellationToken.None);
            if (resolved.IsFailure)
            {
                throw new InvalidOperationException($"The tenant '{slug}' could not be resolved.");
            }

            services.GetRequiredService<ITenantContextSetter>().Set(TenantContext.Create(
                resolved.Value.TenantId,
                resolved.Value.SecretReference!,
                true,
                resolved.Value.Slug));
            return services.GetRequiredService<TenantDbContext>();
        }

        private sealed record DashboardResponseDto(DashboardMetricsDto Metrics);

        private sealed record DashboardMetricsDto(decimal Sales, int Orders);

        private sealed record DashboardMetricDto(JsonElement Value);

        private sealed record DashboardLeakageDto(IReadOnlyList<DashboardLeakageSignalDto> Signals);

        private sealed record DashboardLeakageSignalDto(string Key, int Count);

        private sealed record InsightsDto(string Source);
    }
}
