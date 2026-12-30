using System.Net;
using System.Text.Json;
using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    public sealed partial class AiReadApiTests
    {
        [Fact]
        public async Task AiAnalyticsReconcileWithDashboardAndReportExceptionsWithoutLeakingPersonalData()
        {
            var tenant = fixture.Tenants[0];
            var label = "An" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            var wifi = await flow.ConfigureWifiAsync(label, voucherCount: 4);
            var day = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);

            using var orderAResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(2),
                NewKey("analytics-a"),
                flow.GuestDevice);
            var orderA = await ReadAsync<OrderDto>(orderAResponse, HttpStatusCode.Created);
            var itemA = await ReadFeedItemAsync(flow, orderA.OrderNumber);

            using var orderBResponse = await flow.SubmitOrderAsync(
                ProductAndWifiOrderBody(flow, wifi.PackageId, 25m),
                NewKey("analytics-b"),
                flow.GuestDevice);
            var orderB = await ReadAsync<OrderDto>(orderBResponse, HttpStatusCode.Created);
            var itemB = await ReadFeedItemAsync(flow, orderB.OrderNumber);

            using var orderCResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(3),
                NewKey("analytics-c"),
                flow.GuestDevice);
            var orderC = await ReadAsync<OrderDto>(orderCResponse, HttpStatusCode.Created);
            var itemC = await ReadFeedItemAsync(flow, orderC.OrderNumber);

            using var orderDResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("analytics-d"),
                flow.GuestDevice);
            var orderD = await ReadAsync<OrderDto>(orderDResponse, HttpStatusCode.Created);
            var itemD = await ReadFeedItemAsync(flow, orderD.OrderNumber);

            using var acceptA = await flow.PostAsync($"/orders/{itemA.Id}/accept", body: null);
            await ReadAsync<DecisionDto>(acceptA, HttpStatusCode.OK);
            using var acceptB = await flow.PostAsync($"/orders/{itemB.Id}/accept", body: null);
            await ReadAsync<DecisionDto>(acceptB, HttpStatusCode.OK);
            using var rejectC = await flow.PostAsync(
                $"/orders/{itemC.Id}/reject",
                new { reason = "Analytics rejection reason" });
            await ReadAsync<DecisionDto>(rejectC, HttpStatusCode.OK);

            using var orderWResponse = await flow.SubmitWifiOrderAsync(
                wifi.WifiCode,
                wifi.PackageId,
                "Critical Flow Wifi Guest",
                NewKey("analytics-wifi"));
            var orderW = await ReadAsync<OrderDto>(orderWResponse, HttpStatusCode.Created);

            var billReferenceA = await ReadBillReferenceAsync(flow, orderA.PublicReference);
            var billReferenceB = await ReadBillReferenceAsync(flow, orderB.PublicReference);
            var billIdA = await ReadBillIdAsync(tenant.Slug, itemA.Id);
            var billIdB = await ReadBillIdAsync(tenant.Slug, itemB.Id);
            var billIdW = await ReadBillIdAsync(tenant.Slug, await ReadOrderIdAsync(tenant.Slug, orderW.PublicReference));

            using var proofAResponse = await flow.SubmitPaymentProofAsync(
                billReferenceA,
                10m,
                NewKey("analytics-proof-a"));
            var proofA = await ReadAsync<PaymentProofDto>(proofAResponse, HttpStatusCode.Created);
            using var proofBResponse = await flow.SubmitPaymentProofAsync(
                billReferenceB,
                15m,
                NewKey("analytics-proof-b"));
            var proofB = await ReadAsync<PaymentProofDto>(proofBResponse, HttpStatusCode.Created);
            using var confirmB = await flow.PostAsync(
                $"/payments/{proofB.PaymentId}/confirm",
                new { amount = 15m });
            Assert.Equal(HttpStatusCode.OK, confirmB.StatusCode);
            using var proofB2Response = await flow.SubmitPaymentProofAsync(
                billReferenceB,
                5m,
                NewKey("analytics-proof-b2"));
            var proofB2 = await ReadAsync<PaymentProofDto>(proofB2Response, HttpStatusCode.Created);
            using var rejectProofB2 = await flow.PostAsync(
                $"/payments/{proofB2.PaymentId}/reject",
                new { reason = "Proof does not match the transfer" });
            Assert.Equal(HttpStatusCode.OK, rejectProofB2.StatusCode);

            await SetOrderResponseTimesAsync(
                tenant.Slug,
                itemA.Id,
                day.AddHours(9),
                day.AddHours(10));
            await SetOrderResponseTimesAsync(
                tenant.Slug,
                itemB.Id,
                day.AddHours(9.5),
                day.AddHours(11));
            await SetOrderResponseTimesAsync(
                tenant.Slug,
                itemC.Id,
                day.AddHours(9),
                day.AddHours(13));
            await BackdateOrderAsync(
                tenant.Slug,
                itemD.Id,
                day.AddHours(14),
                day.AddHours(14.5));
            await BackdateOrderAsync(
                tenant.Slug,
                await ReadOrderIdAsync(tenant.Slug, orderW.PublicReference),
                day.AddHours(12),
                day.AddHours(12.5));

            Assert.Equal(billIdA, billIdB);
            await SetBillOpenedAtAsync(tenant.Slug, billIdA, day.AddHours(10));
            await SetBillOpenedAtAsync(tenant.Slug, billIdW, day.AddHours(12));
            await SetPaymentTimesAsync(
                tenant.Slug,
                proofA.PaymentId,
                day.AddHours(10.25),
                day.AddHours(10.25),
                confirmedAt: null);
            await SetPaymentTimesAsync(
                tenant.Slug,
                proofB.PaymentId,
                day.AddHours(11.1),
                day.AddHours(11.2),
                day.AddHours(11.2));
            await SetPaymentTimesAsync(
                tenant.Slug,
                proofB2.PaymentId,
                day.AddHours(11.35),
                day.AddHours(11.45),
                confirmedAt: null);

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Analytics {label}");
            using var client = fixture.CreateClient();

            var before = await ReadCountsAsync(tenant.Slug);
            const string range = "branch_id={0}&from=2026-01-10&to=2026-01-12";
            var branchRange = string.Format(System.Globalization.CultureInfo.InvariantCulture, range, flow.BranchId);

            using var summaryResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/sales/summary?{branchRange}",
                issued.Key);
            var summaryBody = await summaryResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, summaryResponse.StatusCode);
            var summary = JsonSerializer.Deserialize<AiSalesSummaryDto>(summaryBody, JsonOptions)!;
            Assert.Equal("day", summary.GroupBy);
            Assert.Equal(flow.BranchId, summary.BranchId);
            Assert.Equal(87.5m, summary.Sales);
            Assert.Equal(3, summary.Orders);
            Assert.Equal(15m, summary.Collected);
            Assert.Equal(2, summary.Buckets.Count);
            Assert.Equal(new AiSalesBucketDto("2026-01-10", 87.5m, 3), summary.Buckets[0]);
            Assert.Equal(new AiSalesBucketDto("2026-01-11", 0m, 0), summary.Buckets[1]);

            using var otherBranchResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/sales/summary?branch_id={Guid.NewGuid()}&from=2026-01-10&to=2026-01-12",
                issued.Key);
            var otherBranch = await ReadAsync<AiSalesSummaryDto>(otherBranchResponse, HttpStatusCode.OK);
            Assert.Equal(0m, otherBranch.Sales);
            Assert.Equal(0m, otherBranch.Collected);
            Assert.Equal(0, otherBranch.Orders);
            Assert.All(otherBranch.Buckets, bucket =>
            {
                Assert.Equal(0m, bucket.Sales);
                Assert.Equal(0, bucket.Orders);
            });

            using var exclusiveEndResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/sales/summary?branch_id={flow.BranchId}&from=2026-01-11&to=2026-01-12",
                issued.Key);
            var exclusiveEnd = await ReadAsync<AiSalesSummaryDto>(exclusiveEndResponse, HttpStatusCode.OK);
            Assert.Equal(0m, exclusiveEnd.Sales);
            Assert.Equal(0, exclusiveEnd.Orders);
            Assert.Equal(0m, exclusiveEnd.Collected);
            Assert.Equal(new AiSalesBucketDto("2026-01-11", 0m, 0), Assert.Single(exclusiveEnd.Buckets));

            using var hourlyResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/sales/summary?{branchRange}&group_by=hour",
                issued.Key);
            var hourly = await ReadAsync<AiSalesSummaryDto>(hourlyResponse, HttpStatusCode.OK);
            Assert.Equal("hour", hourly.GroupBy);
            Assert.Equal(24, hourly.Buckets.Count);
            Assert.Equal(new AiSalesBucketDto("10", 25m, 1), hourly.Buckets[10]);
            Assert.Equal(new AiSalesBucketDto("11", 37.5m, 1), hourly.Buckets[11]);
            Assert.Equal(new AiSalesBucketDto("12", 25m, 1), hourly.Buckets[12]);
            Assert.Equal(3, hourly.Buckets.Sum(bucket => bucket.Orders));
            Assert.Equal(87.5m, hourly.Buckets.Sum(bucket => bucket.Sales));

            using var dashboardResponse = await flow.GetAsync(
                $"/dashboard?from=2026-01-10&to=2026-01-12&branchId={flow.BranchId}");
            var dashboard = await ReadAsync<DashboardDto>(dashboardResponse, HttpStatusCode.OK);
            Assert.Equal(dashboard.Metrics.Sales, summary.Sales);
            Assert.Equal(dashboard.Metrics.Orders, summary.Orders);
            Assert.Equal(dashboard.Metrics.Collected, summary.Collected);
            foreach (var peak in dashboard.Metrics.PeakHours)
            {
                Assert.Equal(peak.Orders, hourly.Buckets[peak.Hour].Orders);
            }

            using var itemsResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/sales/items?{branchRange}",
                issued.Key);
            var itemsBody = await itemsResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
            var items = JsonSerializer.Deserialize<AiSalesItemPageDto>(itemsBody, JsonOptions)!;
            var item = Assert.Single(items.Items);
            Assert.Equal(flow.ProductId, item.ProductId);
            Assert.Equal($"Critical Flow {label} Product", item.ProductName);
            Assert.Equal(3, item.Quantity);
            Assert.Equal(37.5m, item.Sales);
            var dashboardSeller = Assert.Single(dashboard.Metrics.BestSellersBySales);
            Assert.Equal(dashboardSeller.ProductId, item.ProductId);
            Assert.Equal(dashboardSeller.Quantity, item.Quantity);
            Assert.Equal(dashboardSeller.Sales, item.Sales);

            using var wifiResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/wifi/summary?{branchRange}",
                issued.Key);
            var wifiBody = await wifiResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, wifiResponse.StatusCode);
            var wifiSummary = JsonSerializer.Deserialize<AiWifiSummaryDto>(wifiBody, JsonOptions)!;
            Assert.Equal(2, wifiSummary.EligibleOrders);
            Assert.Equal(1, wifiSummary.WifiOrders);
            Assert.Equal("CafeWide", wifiSummary.TokenScope);
            var voucherCounts = await ReadVoucherCountsAsync(tenant.Slug);
            Assert.Equal(voucherCounts.Available, wifiSummary.Tokens.Available);
            Assert.Equal(voucherCounts.Assigned, wifiSummary.Tokens.Assigned);
            Assert.Equal(voucherCounts.Void, wifiSummary.Tokens.Void);
            Assert.Equal(voucherCounts.Total, wifiSummary.Tokens.Total);
            Assert.Equal(
                decimal.Round((decimal)wifiSummary.WifiOrders / wifiSummary.EligibleOrders, 4),
                dashboard.Metrics.WifiAttachRate.Rate);
            Assert.Null(dashboard.Metrics.WifiAttachRate.Reason);

            using var exceptionsResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/payments/exceptions?{branchRange}",
                issued.Key);
            var exceptionsBody = await exceptionsResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, exceptionsResponse.StatusCode);
            var exceptions = JsonSerializer.Deserialize<AiExceptionPageDto>(exceptionsBody, JsonOptions)!;
            Assert.Equal(5, exceptions.Items.Count);
            Assert.Equal(2, exceptions.Items.Count(entry => entry.Status == "OpenBill"));
            Assert.Equal(1, exceptions.Items.Count(entry => entry.Status == "PendingProof"));
            Assert.Equal(1, exceptions.Items.Count(entry => entry.Status == "RejectedProof"));
            Assert.Equal(1, exceptions.Items.Count(entry => entry.Status == "RejectedOrder"));

            var pendingProof = Assert.Single(exceptions.Items, entry => entry.Status == "PendingProof");
            Assert.Equal(proofA.PaymentId, pendingProof.Id);
            Assert.Equal(10m, pendingProof.Amount);
            Assert.Equal(flow.BranchId, pendingProof.BranchId);
            Assert.InRange(
                (day.AddHours(10.25) - pendingProof.OccurredAt).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));

            var rejectedProof = Assert.Single(exceptions.Items, entry => entry.Status == "RejectedProof");
            Assert.Equal(proofB2.PaymentId, rejectedProof.Id);
            Assert.Equal(5m, rejectedProof.Amount);
            Assert.InRange(
                (day.AddHours(11.45) - rejectedProof.OccurredAt).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));

            var rejectedOrder = Assert.Single(exceptions.Items, entry => entry.Status == "RejectedOrder");
            Assert.Equal(itemC.Id, rejectedOrder.Id);
            Assert.Equal(37.5m, rejectedOrder.Amount);
            Assert.Equal(day.AddHours(13), rejectedOrder.OccurredAt);

            var openBills = exceptions.Items
                .Where(entry => entry.Status == "OpenBill")
                .ToDictionary(entry => entry.Id, entry => entry.Amount);
            Assert.Equal(2, openBills.Count);
            Assert.Equal(47.5m, openBills[billIdA]);
            Assert.Equal(25m, openBills[billIdW]);

            foreach (var (status, expectedCount) in new[]
                     {
                         ("OpenBill", 2),
                         ("openbill", 2),
                         ("PendingProof", 1),
                         ("RejectedProof", 1),
                         ("rejectedorder", 1),
                     })
            {
                using var filteredResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/payments/exceptions?{branchRange}&status={status}",
                    issued.Key);
                var filtered = await ReadAsync<AiExceptionPageDto>(filteredResponse, HttpStatusCode.OK);
                Assert.Equal(expectedCount, filtered.Items.Count);
                Assert.All(filtered.Items, entry =>
                    Assert.Equal(status, entry.Status, ignoreCase: true));
            }

            using var exceptionsFirstPageResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/payments/exceptions?{branchRange}&page=1&pageSize=2",
                issued.Key);
            var exceptionsFirstPage = await ReadAsync<AiExceptionPageDto>(
                exceptionsFirstPageResponse,
                HttpStatusCode.OK);
            Assert.Equal(2, exceptionsFirstPage.Items.Count);
            Assert.Equal(1, exceptionsFirstPage.Page);
            Assert.Equal(2, exceptionsFirstPage.PageSize);
            Assert.Null(exceptionsFirstPage.TotalCount);
            Assert.True(exceptionsFirstPage.HasNextPage);
            using var exceptionsLastPageResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/payments/exceptions?{branchRange}&page=3&pageSize=2",
                issued.Key);
            var exceptionsLastPage = await ReadAsync<AiExceptionPageDto>(
                exceptionsLastPageResponse,
                HttpStatusCode.OK);
            Assert.Single(exceptionsLastPage.Items);
            Assert.False(exceptionsLastPage.HasNextPage);

            using var voucherCodeScope = fixture.Services.CreateScope();
            var voucherDb = await CreateTenantDbContextAsync(voucherCodeScope.ServiceProvider, tenant.Slug);
            var voucherCode = await voucherDb.WifiVouchers
                .AsNoTracking()
                .Select(voucher => voucher.Code)
                .FirstAsync();
            var allBodies = string.Join('\n', summaryBody, itemsBody, wifiBody, exceptionsBody);
            Assert.DoesNotContain(flow.GuestName, allBodies, StringComparison.Ordinal);
            Assert.DoesNotContain(voucherCode, allBodies, StringComparison.Ordinal);
            Assert.DoesNotContain("Critical Flow Wifi Guest", allBodies, StringComparison.Ordinal);
            Assert.DoesNotContain("guestDisplayName", allBodies, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("wifiCode", allBodies, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("email", allBodies, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("phone", allBodies, StringComparison.OrdinalIgnoreCase);

            var after = await ReadCountsAsync(tenant.Slug);
            Assert.Equal(before, after);
        }

        [Fact]
        public async Task AiAnalyticsRoutesRequireTheTenantKeyAndRejectUnknownOrInvalidParameters()
        {
            var tenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"AnalyticsContract {Guid.NewGuid():N}");
            var otherKey = await IssueKeyAsync(admin, otherTenant.TenantId, $"AnalyticsOther {Guid.NewGuid():N}");
            using var client = fixture.CreateClient();

            const string range = "from=2026-01-10&to=2026-01-12";
            var validPaths = new[]
            {
                $"/ai/sales/summary?{range}",
                $"/ai/sales/items?{range}",
                $"/ai/payments/exceptions?{range}",
                $"/ai/wifi/summary?{range}",
            };

            foreach (var path in validPaths)
            {
                using var valid = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

                using var missing = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, key: null);
                Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);

                using var wrongTenant = await SendAiAsync(client, HttpMethod.Get, otherTenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.Unauthorized, wrongTenant.StatusCode);

                using var otherKeyOnTenant = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, otherKey.Key);
                Assert.Equal(HttpStatusCode.Unauthorized, otherKeyOnTenant.StatusCode);
            }

            var badRequests = new[]
            {
                "/ai/sales/summary?from=2026-01-10&to=2026-01-12&group_by=week",
                "/ai/sales/summary?from=2026-01-10&to=2026-01-10",
                "/ai/sales/summary?from=2026-01-01&to=2027-01-03",
                "/ai/sales/summary?to=2026-01-12",
                "/ai/sales/summary?from=2026-01-10",
                "/ai/sales/summary?from=2026-01-10&to=2026-01-12&groupBy=day",
                "/ai/sales/summary?from=2026-01-10&to=2026-01-12&date=2026-01-10",
                "/ai/sales/items?from=2026-01-10&to=2026-01-12&pageSize=101",
                "/ai/sales/items?from=2026-01-10&to=2026-01-12&page=0",
                "/ai/sales/items?from=2026-01-10&to=2026-01-12&unknown=1",
                "/ai/sales/items?from=2026-01-01&to=2027-01-03",
                "/ai/payments/exceptions?from=2026-01-10&to=2026-01-12&status=Rejected",
                "/ai/payments/exceptions?from=2026-01-10&to=2026-01-12&unknown=1",
                "/ai/payments/exceptions?from=2026-01-01&to=2027-01-03",
                "/ai/wifi/summary?from=2026-01-10&to=2026-01-12&status=OpenBill",
                "/ai/wifi/summary?from=2026-01-10&to=2026-01-12&foo=bar",
                "/ai/wifi/summary?from=2026-01-01&to=2027-01-03",
            };

            foreach (var path in badRequests)
            {
                using var response = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        [Fact]
        public async Task AiAnalyticsGroupSalesByCafeLocalDayAndHour()
        {
            var tenant = fixture.Tenants[1];
            var label = "Zone" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);

            var orderIds = new List<Guid>();
            for (var index = 0; index < 2; index++)
            {
                using var created = await flow.SubmitOrderAsync(
                    flow.OrderBody(1),
                    NewKey($"analytics-zone-{index}"),
                    flow.GuestDevice);
                var order = await ReadAsync<OrderDto>(created, HttpStatusCode.Created);
                var item = await ReadFeedItemAsync(flow, order.OrderNumber);
                using var accepted = await flow.PostAsync($"/orders/{item.Id}/accept", body: null);
                await ReadAsync<DecisionDto>(accepted, HttpStatusCode.OK);
                orderIds.Add(item.Id);
            }

            var afterLocalMidnight = new DateTimeOffset(2025, 12, 29, 15, 30, 0, TimeSpan.Zero);
            var beforeLocalMidnight = new DateTimeOffset(2025, 12, 29, 14, 30, 0, TimeSpan.Zero);
            await SetOrderResponseTimesAsync(
                tenant.Slug,
                orderIds[0],
                afterLocalMidnight.AddMinutes(-5),
                afterLocalMidnight);
            await SetOrderResponseTimesAsync(
                tenant.Slug,
                orderIds[1],
                beforeLocalMidnight.AddMinutes(-5),
                beforeLocalMidnight);

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"AnalyticsZone {label}");
            using var client = fixture.CreateClient();

            await SetCafeTimezoneAsync(tenant.Slug, "Asia/Tokyo");
            try
            {
                using var dayResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/sales/summary?branch_id={flow.BranchId}&from=2025-12-30&to=2025-12-31&group_by=day",
                    issued.Key);
                var daySummary = await ReadAsync<AiSalesSummaryDto>(dayResponse, HttpStatusCode.OK);
                Assert.Equal(flow.Price, daySummary.Sales);
                Assert.Equal(1, daySummary.Orders);
                var dayBucket = Assert.Single(daySummary.Buckets, bucket => bucket.Orders > 0);
                Assert.Equal("2025-12-30", dayBucket.Bucket);
                Assert.Equal(flow.Price, dayBucket.Sales);

                using var hourResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/sales/summary?branch_id={flow.BranchId}&from=2025-12-29&to=2025-12-31&group_by=hour",
                    issued.Key);
                var hourSummary = await ReadAsync<AiSalesSummaryDto>(hourResponse, HttpStatusCode.OK);
                Assert.Equal(24, hourSummary.Buckets.Count);
                Assert.Equal(2, hourSummary.Orders);
                Assert.Equal(flow.Price * 2m, hourSummary.Sales);
                Assert.Equal(new AiSalesBucketDto("23", flow.Price, 1), hourSummary.Buckets[23]);
                Assert.Equal(new AiSalesBucketDto("00", flow.Price, 1), hourSummary.Buckets[0]);
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        private static object ProductAndWifiOrderBody(
            CriticalFlowScenario flow,
            Guid packageId,
            decimal packagePrice)
        {
            return new
            {
                code = flow.TableCode,
                serviceType = "DineIn",
                guestDisplayName = flow.GuestName,
                expectedTotal = flow.Price + packagePrice,
                lines = new object[]
                {
                    new
                    {
                        productId = flow.ProductId,
                        sizeId = flow.SizeId,
                        addonIds = Array.Empty<Guid>(),
                        quantity = 1,
                        expectedUnitPrice = flow.Price,
                        expectedAddonPrices = Array.Empty<decimal>(),
                    },
                    new
                    {
                        productId = Guid.Empty,
                        sizeId = Guid.Empty,
                        addonIds = Array.Empty<Guid>(),
                        quantity = 1,
                        expectedUnitPrice = packagePrice,
                        expectedAddonPrices = Array.Empty<decimal>(),
                        wifiPackageId = packageId,
                    },
                },
            };
        }

        private static async Task<FeedItemDto> ReadFeedItemAsync(
            CriticalFlowScenario flow,
            int orderNumber)
        {
            using var response = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await ReadAsync<FeedPageDto>(response, HttpStatusCode.OK);
            return Assert.Single(feed.Items, item => item.OrderNumber == orderNumber);
        }

        private static async Task<string> ReadBillReferenceAsync(
            CriticalFlowScenario flow,
            string publicReference)
        {
            using var response = await flow.GetAsync($"/guest/orders/{publicReference}");
            var status = await ReadAsync<OrderStatusDto>(response, HttpStatusCode.OK);
            return Assert.IsType<string>(status.BillReference);
        }

        private async Task<Guid> ReadOrderIdAsync(string slug, string publicReference)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return await db.Orders.AsNoTracking()
                .Where(order => order.PublicReference == publicReference)
                .Select(order => order.Id)
                .SingleAsync();
        }

        private async Task<Guid> ReadBillIdAsync(string slug, Guid orderId)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            var billId = await db.Orders.AsNoTracking()
                .Where(order => order.Id == orderId)
                .Select(order => order.BillId)
                .SingleAsync();
            return Assert.IsType<Guid>(billId);
        }

        private async Task SetBillOpenedAtAsync(string slug, Guid billId, DateTimeOffset openedAt)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.Bills
                .Where(bill => bill.Id == billId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(bill => bill.OpenedAt, openedAt));
        }

        private async Task SetPaymentTimesAsync(
            string slug,
            Guid paymentId,
            DateTimeOffset createdAt,
            DateTimeOffset updatedAt,
            DateTimeOffset? confirmedAt)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.Payments
                .Where(payment => payment.Id == paymentId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(payment => payment.CreatedAt, createdAt)
                    .SetProperty(payment => payment.UpdatedAt, updatedAt)
                    .SetProperty(payment => payment.ConfirmedAt, confirmedAt));
        }

        private async Task<VoucherCounts> ReadVoucherCountsAsync(string slug)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            var counts = await db.WifiVouchers.AsNoTracking()
                .GroupBy(voucher => voucher.Status)
                .Select(group => new { Status = group.Key, Count = group.Count() })
                .ToListAsync();
            var available = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Available)?.Count ?? 0;
            var assigned = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Assigned)?.Count ?? 0;
            var voided = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Void)?.Count ?? 0;
            return new VoucherCounts(available, assigned, voided, available + assigned + voided);
        }

        private sealed record VoucherCounts(int Available, int Assigned, int Void, int Total);

        private sealed record AiSalesBucketDto(string Bucket, decimal Sales, int Orders);

        private sealed record AiSalesSummaryDto(
            DateOnly From,
            DateOnly To,
            Guid? BranchId,
            string GroupBy,
            decimal Sales,
            decimal Collected,
            int Orders,
            IReadOnlyList<AiSalesBucketDto> Buckets);

        private sealed record AiSalesItemDto(
            Guid ProductId,
            string ProductName,
            int Quantity,
            decimal Sales);

        private sealed record AiSalesItemPageDto(
            IReadOnlyList<AiSalesItemDto> Items,
            int Page,
            int PageSize,
            int? TotalCount,
            bool HasNextPage);

        private sealed record AiPaymentExceptionDto(
            string Status,
            Guid Id,
            Guid BranchId,
            decimal Amount,
            DateTimeOffset OccurredAt);

        private sealed record AiExceptionPageDto(
            IReadOnlyList<AiPaymentExceptionDto> Items,
            int Page,
            int PageSize,
            int? TotalCount,
            bool HasNextPage);

        private sealed record AiWifiTokenCountsDto(int Available, int Assigned, int Void, int Total);

        private sealed record AiWifiSummaryDto(
            int EligibleOrders,
            int WifiOrders,
            AiWifiTokenCountsDto Tokens,
            string TokenScope);

        private sealed record DashboardBestSellerDto(
            Guid ProductId,
            string Name,
            int Quantity,
            decimal Sales);

        private sealed record DashboardPeakHourDto(int Hour, int Orders);

        private sealed record DashboardWifiAttachRateDto(decimal? Rate, string? Reason);

        private sealed record DashboardMetricsDto(
            decimal Sales,
            decimal Collected,
            int Orders,
            IReadOnlyList<DashboardBestSellerDto> BestSellersBySales,
            IReadOnlyList<DashboardPeakHourDto> PeakHours,
            DashboardWifiAttachRateDto WifiAttachRate);

        private sealed record DashboardDto(DashboardMetricsDto Metrics);
    }
}
