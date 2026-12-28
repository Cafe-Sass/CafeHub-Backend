using System.Net;
using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class PrintingTests(CafeHubAppFixture fixture)
    {
        [Fact]
        public async Task AcceptingAnOrderForAStationProductQueuesExactlyOneTicket()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Ticket");
            var printing = await flow.ConfigurePrintingAsync("Ticket");

            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("ticket"),
                flow.GuestDevice);
            var order = await ReadAsync<OrderDto>(createdResponse, HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await ReadAsync<FeedPageDto>(feedResponse, HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            using var acceptedResponse = await flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null);
            await ReadAsync<DecisionDto>(acceptedResponse, HttpStatusCode.OK);

            // AcceptOrderCommandHandler.cs:88 adds the ticket to the change tracker and
            // WifiVoucherStore.cs:87 saves it, so the accept publishes exactly one job.
            var jobs = await flow.GetOrderTicketJobsAsync();
            var ticket = Assert.Single(jobs, job => job.SourceId == feedItem.Id);
            Assert.Equal("OrderTicket", ticket.DocumentType);
            Assert.Equal("Order", ticket.SourceType);
            Assert.Equal(printing.PrinterId, ticket.PrinterId);
            Assert.Equal("Queued", ticket.Status);
        }

        [Fact]
        public async Task ConcurrentAcceptsOfAStationOrderGiveOneSuccessOneConflictAndOneTicket()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Ticket Race");
            var printing = await flow.ConfigurePrintingAsync("Ticket Race");

            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("ticket-race"),
                flow.GuestDevice);
            var order = await ReadAsync<OrderDto>(createdResponse, HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await ReadAsync<FeedPageDto>(feedResponse, HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            var responses = await Task.WhenAll(
                flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null),
                flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null));
            try
            {
                Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
                var conflict = Assert.Single(
                    responses,
                    response => response.StatusCode == HttpStatusCode.Conflict);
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

            var jobs = await flow.GetOrderTicketJobsAsync();
            var ticket = Assert.Single(jobs, job => job.SourceId == feedItem.Id);
            Assert.Equal(printing.PrinterId, ticket.PrinterId);
        }
    }
}
