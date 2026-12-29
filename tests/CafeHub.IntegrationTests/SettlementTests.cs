using System.Net;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class SettlementTests(CafeHubAppFixture fixture)
    {
        [Fact]
        public async Task CashAndOnlineSettlementOfOneBillNeverDoubleCountsTheTotal()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Settlement");

            var total = flow.Price * 2m;
            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(2),
                NewKey("settlement"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            using var acceptedResponse = await flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null);
            await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.DecisionDto>(
                acceptedResponse,
                HttpStatusCode.OK);

            using var statusResponse = await flow.GetAsync($"/guest/orders/{order.PublicReference}");
            var status = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderStatusDto>(
                statusResponse,
                HttpStatusCode.OK);
            var billReference = Assert.IsType<string>(status.BillReference);

            using var billsResponse = await flow.GetAsync($"/bills?BranchId={flow.BranchId}&PageSize=100");
            var bills = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillPageDto>(
                billsResponse,
                HttpStatusCode.OK);
            var billItem = Assert.Single(bills.Items, item => item.PublicReference == billReference);

            using var proofResponse = await flow.SubmitPaymentProofAsync(
                billReference,
                10m,
                NewKey("proof"));
            var proof = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.PaymentProofDto>(
                proofResponse,
                HttpStatusCode.Created);
            Assert.Equal("PendingReview", proof.Status);

            using var paymentsResponse = await flow.GetAsync(
                $"/payments?BranchId={flow.BranchId}&BillId={billItem.Id}&PageSize=10");
            var payments = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.PaymentPageDto>(
                paymentsResponse,
                HttpStatusCode.OK);
            var pending = Assert.Single(payments.Items, item => item.Id == proof.PaymentId);
            Assert.Equal(10m, pending.ClaimedAmount);

            using var confirmedResponse = await flow.PostAsync(
                $"/payments/{proof.PaymentId}/confirm",
                new { amount = 10m });
            Assert.Equal(HttpStatusCode.OK, confirmedResponse.StatusCode);

            using var afterOnlineResponse = await flow.GetAsync($"/bills/{billItem.Id}");
            var afterOnline = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                afterOnlineResponse,
                HttpStatusCode.OK);
            Assert.Equal(10m, afterOnline.PaidAmount);
            Assert.Equal(total - 10m, afterOnline.RemainingAmount);

            using var cashResponse = await flow.CashPaymentAsync(
                billItem.Id,
                total - 10m,
                feedItem.Id,
                NewKey("cash"));
            var cash = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.CashPaymentDto>(
                cashResponse,
                HttpStatusCode.OK);
            Assert.Equal(total - 10m, cash.Amount);

            using var settledResponse = await flow.GetAsync($"/bills/{billItem.Id}");
            var settled = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                settledResponse,
                HttpStatusCode.OK);
            Assert.Equal(total, settled.PaidAmount);
            Assert.Equal(0m, settled.RemainingAmount);

            // The cash payment settled the bill in its own transaction, so the bill is Closed here and
            // SubmitPaymentProofCommandHandler.cs:46 answers BillingErrors.NotFound, which is HTTP 404.
            using var excessProofResponse = await flow.SubmitPaymentProofAsync(
                billReference,
                1m,
                NewKey("proof"));
            Assert.Equal(HttpStatusCode.NotFound, excessProofResponse.StatusCode);
        }

        [Fact]
        public async Task ConcurrentCashPaymentsForOneBillCountTheTotalOnce()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Concurrent Cash");

            var total = flow.Price;
            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("cash-race"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            using var acceptedResponse = await flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null);
            await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.DecisionDto>(
                acceptedResponse,
                HttpStatusCode.OK);

            using var statusResponse = await flow.GetAsync($"/guest/orders/{order.PublicReference}");
            var status = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderStatusDto>(
                statusResponse,
                HttpStatusCode.OK);
            var billReference = Assert.IsType<string>(status.BillReference);

            using var billsResponse = await flow.GetAsync($"/bills?BranchId={flow.BranchId}&PageSize=100");
            var bills = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillPageDto>(
                billsResponse,
                HttpStatusCode.OK);
            var billItem = Assert.Single(bills.Items, item => item.PublicReference == billReference);

            var responses = await Task.WhenAll(Enumerable.Range(0, 3)
                .Select(index => flow.CashPaymentAsync(
                    billItem.Id,
                    total,
                    feedItem.Id,
                    NewKey($"cash-race-{index}"))));
            try
            {
                Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
                Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            using var settledResponse = await flow.GetAsync($"/bills/{billItem.Id}");
            var settled = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                settledResponse,
                HttpStatusCode.OK);
            Assert.Equal(total, settled.PaidAmount);
            Assert.Equal(0m, settled.RemainingAmount);
        }
    }
}
