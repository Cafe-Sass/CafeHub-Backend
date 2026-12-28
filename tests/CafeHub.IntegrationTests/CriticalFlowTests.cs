using System.Net;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class CriticalFlowTests(CafeHubAppFixture fixture)
    {
        [Fact]
        public async Task GuestOrderPaymentAndCloseProduceMatchingReceipts()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Order");

            using var qrResponse = await flow.GetAsync($"/guest/qr/{flow.TableCode}");
            var qr = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.QrContextDto>(
                qrResponse,
                HttpStatusCode.OK);
            Assert.Equal(flow.TableId, qr.TableId);

            using var menuResponse = await flow.GetAsync($"/guest/qr/{flow.TableCode}/menu?PageSize=50");
            var menu = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.MenuPageDto>(
                menuResponse,
                HttpStatusCode.OK);
            var menuItem = Assert.Single(menu.Items, item => item.Id == flow.ProductId);
            var size = Assert.Single(menuItem.Sizes);
            Assert.Equal(flow.Price, size.Price);
            var total = size.Price * 2m;

            var orderBody = flow.OrderBody(2);
            var orderKey = NewKey("order");
            using var createdResponse = await flow.SubmitOrderAsync(orderBody, orderKey, flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);
            Assert.Equal(total, order.TotalAmount);

            using var replayResponse = await flow.SubmitOrderAsync(orderBody, orderKey, flow.GuestDevice);
            var replay = await CriticalFlowScenario.ReadSuccessAsync<CriticalFlowScenario.OrderDto>(replayResponse);
            Assert.Equal(order.PublicReference, replay.PublicReference);

            using var changedResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(3),
                orderKey,
                flow.GuestDevice);
            Assert.Equal(HttpStatusCode.Conflict, changedResponse.StatusCode);

            using var missingKeyResponse = await flow.SubmitOrderAsync(orderBody, idempotencyKey: null);
            Assert.Equal(HttpStatusCode.BadRequest, missingKeyResponse.StatusCode);

            using var trackedResponse = await flow.GetAsync($"/guest/orders/{order.PublicReference}");
            var tracked = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderStatusDto>(
                trackedResponse,
                HttpStatusCode.OK);
            Assert.Equal(order.Status, tracked.Status);
            Assert.Equal(total, tracked.TotalAmount);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item =>
                item.OrderNumber == order.OrderNumber && item.GuestDisplayName == flow.GuestName);

            using var acceptedResponse = await flow.PostAsync($"/orders/{feedItem.Id}/accept", body: null);
            var decision = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.DecisionDto>(
                acceptedResponse,
                HttpStatusCode.OK);
            Assert.Equal("Accepted", decision.Status);

            using var acceptedTrackedResponse = await flow.GetAsync($"/guest/orders/{order.PublicReference}");
            var acceptedTracked = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderStatusDto>(
                acceptedTrackedResponse,
                HttpStatusCode.OK);
            Assert.False(string.IsNullOrWhiteSpace(acceptedTracked.BillReference));

            using var billsResponse = await flow.GetAsync($"/bills?BranchId={flow.BranchId}&PageSize=100");
            var bills = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillPageDto>(
                billsResponse,
                HttpStatusCode.OK);
            var billItem = Assert.Single(bills.Items, item =>
                item.PublicReference == acceptedTracked.BillReference);

            using var billResponse = await flow.GetAsync($"/bills/{billItem.Id}");
            var bill = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                billResponse,
                HttpStatusCode.OK);
            Assert.Equal(total, bill.TotalAmount);
            Assert.Equal(total, bill.RemainingAmount);

            using var zeroPayment = await flow.CashPaymentAsync(
                billItem.Id,
                0m,
                feedItem.Id,
                NewKey("cash"));
            Assert.Equal(HttpStatusCode.BadRequest, zeroPayment.StatusCode);

            using var overPayment = await flow.CashPaymentAsync(
                billItem.Id,
                total + 1000m,
                feedItem.Id,
                NewKey("cash"));
            Assert.Equal(HttpStatusCode.Conflict, overPayment.StatusCode);

            var paymentKey = NewKey("cash");
            using var paidResponse = await flow.CashPaymentAsync(billItem.Id, total, feedItem.Id, paymentKey);
            var payment = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.CashPaymentDto>(
                paidResponse,
                HttpStatusCode.OK);
            Assert.Equal(total, payment.Amount);

            using var paidReplayResponse = await flow.CashPaymentAsync(billItem.Id, total, feedItem.Id, paymentKey);
            var paidReplay = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.CashPaymentDto>(
                paidReplayResponse,
                HttpStatusCode.OK);
            Assert.Equal(payment.PaymentId, paidReplay.PaymentId);

            using var secondPaymentResponse = await flow.CashPaymentAsync(
                billItem.Id,
                total,
                feedItem.Id,
                NewKey("cash"));
            Assert.Equal(HttpStatusCode.Conflict, secondPaymentResponse.StatusCode);

            using var paidBillResponse = await flow.GetAsync($"/bills/{billItem.Id}");
            var paidBill = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                paidBillResponse,
                HttpStatusCode.OK);
            Assert.Equal(total, paidBill.PaidAmount);
            Assert.Equal(0m, paidBill.RemainingAmount);

            using var closedResponse = await flow.PostAsync(
                $"/bills/{billItem.Id}/close",
                new { reason = "Critical flow close" });
            var closed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BillDto>(
                closedResponse,
                HttpStatusCode.OK);
            Assert.Equal("Closed", closed.Status);
            Assert.NotNull(closed.ReceiptId);

            using var staffReceiptResponse = await flow.GetAsync($"/receipts/{closed.ReceiptId}");
            var staffReceipt = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.ReceiptDto>(
                staffReceiptResponse,
                HttpStatusCode.OK);
            using var guestReceiptResponse = await flow.GetAsync($"/guest/receipts/{billItem.PublicReference}");
            var guestReceipt = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.ReceiptDto>(
                guestReceiptResponse,
                HttpStatusCode.OK);
            Assert.Equal(staffReceipt.ReceiptNumber, guestReceipt.ReceiptNumber);
            Assert.Equal(total, guestReceipt.PaidAmount);
        }

        [Fact]
        public async Task WifiPurchaseAssignsOneVoucherAndReplaysTheSameOrder()
        {
            var tenant = fixture.Tenants[1];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Wifi");

            var wifi = await flow.ConfigureWifiAsync("Wifi", voucherCount: 2);
            Assert.Equal(22, wifi.WifiCode.Length);

            using var beforeResponse = await flow.GetAsync($"/wifi/packages/{wifi.PackageId}/vouchers/summary");
            var before = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.VoucherSummaryDto>(
                beforeResponse,
                HttpStatusCode.OK);
            Assert.Equal(2, before.Available);

            var orderKey = NewKey("wifi");
            using var createdResponse = await flow.SubmitWifiOrderAsync(
                wifi.WifiCode,
                wifi.PackageId,
                "Critical Flow Wifi Guest",
                orderKey);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);
            Assert.Equal("Accepted", order.Status);

            using var replayResponse = await flow.SubmitWifiOrderAsync(
                wifi.WifiCode,
                wifi.PackageId,
                "Critical Flow Wifi Guest",
                orderKey);
            var replay = await CriticalFlowScenario.ReadSuccessAsync<CriticalFlowScenario.OrderDto>(replayResponse);
            Assert.Equal(order.PublicReference, replay.PublicReference);

            using var afterResponse = await flow.GetAsync($"/wifi/packages/{wifi.PackageId}/vouchers/summary");
            var after = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.VoucherSummaryDto>(
                afterResponse,
                HttpStatusCode.OK);
            Assert.Equal(before.Available - 1, after.Available);
            Assert.Equal(before.Assigned + 1, after.Assigned);

            using var trackedResponse = await flow.GetAsync($"/guest/orders/{order.PublicReference}");
            var tracked = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderStatusDto>(
                trackedResponse,
                HttpStatusCode.OK);
            Assert.Equal(order.OrderNumber, tracked.OrderNumber);
        }

        [Fact]
        public async Task OrderIsNotVisibleToAnotherTenant()
        {
            var ownerTenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, ownerTenant, "Isolation");

            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("isolation"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item =>
                item.OrderNumber == order.OrderNumber && item.GuestDisplayName == flow.GuestName);

            using var otherClient = await CriticalFlowScenario.LoginAsync(fixture, otherTenant);
            using var getResponse = await otherClient.GetAsync(
                $"/t/{otherTenant.Slug}/api/v1/orders/{feedItem.Id}");
            Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

            using var acceptRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"/t/{otherTenant.Slug}/api/v1/orders/{feedItem.Id}/accept");
            using var acceptResponse = await otherClient.SendAsync(acceptRequest);
            Assert.Equal(HttpStatusCode.NotFound, acceptResponse.StatusCode);

            // The owner's token names tenant A, so tenant B's slug refuses it before any lookup.
            // TenantJwtBearerEvents answers a tenant mismatch with the uniform 404 TenantUnavailable.
            using var foreignTokenFeed = await flow.GetAsThisUserAsync(
                otherTenant.Slug,
                $"/orders?BranchId={flow.BranchId}&PageSize=10");
            Assert.Equal(HttpStatusCode.NotFound, foreignTokenFeed.StatusCode);

            using var foreignTokenAccept = await flow.PostOnSlugAsync(
                otherTenant.Slug,
                $"/orders/{feedItem.Id}/accept");
            Assert.Equal(HttpStatusCode.NotFound, foreignTokenAccept.StatusCode);
        }
    }
}
