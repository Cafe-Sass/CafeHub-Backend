using System.Net;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class ConcurrencyTests(CafeHubAppFixture fixture)
    {
        private const int ConcurrentCallers = 5;

        [Fact]
        public async Task ConcurrentIdenticalSubmissionsCreateOneOrderAndReplayForEveryOtherCaller()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Concurrent");
            var baseline = await flow.CountOrdersAsync();

            var guestKey = NewKey("guest-concurrent");
            var guestResponses = await Task.WhenAll(Enumerable.Range(0, ConcurrentCallers)
                .Select(_ => flow.SubmitOrderAsync(flow.OrderBody(1), guestKey, flow.GuestDevice)));
            try
            {
                AssertAllSucceeded(guestResponses);
                var guestOrder = await AssertSingleOrderCreatedAsync(guestResponses);
                await AssertFeedHasOneOrderAsync(flow, guestOrder.OrderNumber);
                Assert.Equal(baseline + 1, await flow.CountOrdersAsync());
            }
            finally
            {
                foreach (var response in guestResponses)
                {
                    response.Dispose();
                }
            }

            var assistedKey = NewKey("assisted-concurrent");
            var assistedResponses = await Task.WhenAll(Enumerable.Range(0, ConcurrentCallers)
                .Select(_ => flow.SubmitAssistedAsync(flow.AssistedOrderBody(1), assistedKey)));
            try
            {
                AssertAllSucceeded(assistedResponses);
                var assistedOrder = await AssertSingleOrderCreatedAsync(assistedResponses);
                await AssertFeedHasOneOrderAsync(flow, assistedOrder.OrderNumber);
                Assert.Equal(baseline + 2, await flow.CountOrdersAsync());
            }
            finally
            {
                foreach (var response in assistedResponses)
                {
                    response.Dispose();
                }
            }

            var wifi = await flow.ConfigureWifiAsync("Concurrent", voucherCount: 2);
            var wifiKey = NewKey("wifi-concurrent");
            var wifiResponses = await Task.WhenAll(Enumerable.Range(0, ConcurrentCallers)
                .Select(_ => flow.SubmitWifiOrderAsync(
                    wifi.WifiCode,
                    wifi.PackageId,
                    "Concurrent Wifi Guest",
                    wifiKey)));
            try
            {
                AssertAllSucceeded(wifiResponses);
                var wifiOrder = await AssertSingleOrderCreatedAsync(wifiResponses);
                await AssertFeedHasOneOrderAsync(flow, wifiOrder.OrderNumber);
                Assert.Equal(baseline + 3, await flow.CountOrdersAsync());
            }
            finally
            {
                foreach (var response in wifiResponses)
                {
                    response.Dispose();
                }
            }

            using var summaryResponse = await flow.GetAsync($"/wifi/packages/{wifi.PackageId}/vouchers/summary");
            var summary = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.VoucherSummaryDto>(
                summaryResponse,
                HttpStatusCode.OK);
            Assert.Equal(1, summary.Available);
            Assert.Equal(1, summary.Assigned);
        }

        [Fact]
        public async Task ConcurrentAcceptsOfAnOrderWithoutAStationGiveOneSuccessAndOneConflict()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Accept");

            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("accept"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            var responses = await Task.WhenAll(
                flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null),
                flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null));
            try
            {
                Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
                var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
                var body = await conflict.Content.ReadAsStringAsync();
                Assert.Contains("Orders.StatusConflict", body, StringComparison.Ordinal);
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }
        }

        private static void AssertAllSucceeded(IEnumerable<HttpResponseMessage> responses)
        {
            foreach (var response in responses)
            {
                Assert.True(
                    response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created,
                    $"Unexpected status {(int)response.StatusCode}: {response.Content.ReadAsStringAsync().GetAwaiter().GetResult()}");
            }
        }

        private static async Task<CriticalFlowScenario.OrderDto> AssertSingleOrderCreatedAsync(
            IEnumerable<HttpResponseMessage> responses)
        {
            CriticalFlowScenario.OrderDto? first = null;
            foreach (var response in responses)
            {
                var order = await CriticalFlowScenario.ReadSuccessAsync<CriticalFlowScenario.OrderDto>(response);
                first ??= order;
                Assert.Equal(first.PublicReference, order.PublicReference);
            }

            return first ?? throw new InvalidOperationException("No response was returned.");
        }

        private static async Task AssertFeedHasOneOrderAsync(
            CriticalFlowScenario flow,
            int orderNumber)
        {
            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            Assert.Single(feed.Items, item => item.OrderNumber == orderNumber);
        }
    }
}
