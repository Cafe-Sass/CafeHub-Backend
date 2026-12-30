using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CafeHub.Application.Ai;
using CafeHub.Application.Printing;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Master;
using CafeHub.Infrastructure.Persistence.Master.Audit;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed partial class AiReadApiTests(CafeHubAppFixture fixture)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        [Fact]
        public async Task AdminLifecycleReturnsTheRawKeyOnceRecordsAuditAndInvalidatesTheKey()
        {
            var tenant = fixture.Tenants[0];
            using var admin = await CreateAdminClientAsync();
            using var aiClient = fixture.CreateClient();

            var created = await IssueKeyAsync(admin, tenant.TenantId, $"Lifecycle {Guid.NewGuid():N}");
            Assert.True(ConnectorKeys.IsWellFormed(created.Key));
            Assert.Equal(64, created.Key.Length);
            Assert.Equal(tenant.TenantId, created.TenantId);
            Assert.Equal("Active", created.Status);

            using var listResponse = await admin.GetAsync($"/api/v1/admin/tenants/{tenant.TenantId}/ai-keys");
            var listBody = await listResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
            Assert.DoesNotContain(created.Key, listBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ConnectorKeys.Hash(created.Key), listBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("keyHash", listBody, StringComparison.OrdinalIgnoreCase);
            var listed = Assert.Single(
                JsonSerializer.Deserialize<IReadOnlyList<AiKeyDto>>(listBody, JsonOptions)!,
                key => key.Id == created.Id);
            Assert.Equal("Active", listed.Status);
            Assert.Null(listed.RevokedAt);

            var createAudit = Assert.Single(
                await ReadAuditsAsync(created.Id),
                record => record.ActionCode == "ai_service_keys.created.succeeded");
            Assert.Equal("PlatformAdmin", createAudit.ActorKind);
            Assert.Equal("ai_service_key", createAudit.SubjectType);
            Assert.Null(createAudit.BeforeState);
            Assert.Null(createAudit.AfterState);

            using var oldKeyResponse = await SendAiAsync(aiClient, HttpMethod.Get, tenant.Slug, "/ai/branches", created.Key);
            Assert.Equal(HttpStatusCode.OK, oldKeyResponse.StatusCode);

            using var rotateResponse = await admin.PostAsync(
                $"/api/v1/admin/tenants/{tenant.TenantId}/ai-keys/{created.Id}/rotate",
                content: null);
            var rotated = await ReadAsync<IssuedAiKeyDto>(rotateResponse, HttpStatusCode.OK);
            Assert.Equal(created.Id, rotated.Id);
            Assert.True(ConnectorKeys.IsWellFormed(rotated.Key));
            Assert.NotEqual(created.Key, rotated.Key);

            using var expiredResponse = await SendAiAsync(aiClient, HttpMethod.Get, tenant.Slug, "/ai/branches", created.Key);
            Assert.Equal(HttpStatusCode.Unauthorized, expiredResponse.StatusCode);
            using var rotatedResponse = await SendAiAsync(aiClient, HttpMethod.Get, tenant.Slug, "/ai/branches", rotated.Key);
            Assert.Equal(HttpStatusCode.OK, rotatedResponse.StatusCode);
            Assert.Single(
                await ReadAuditsAsync(created.Id),
                record => record.ActionCode == "ai_service_keys.rotated.succeeded");

            using var revokeResponse = await admin.PostAsync(
                $"/api/v1/admin/tenants/{tenant.TenantId}/ai-keys/{created.Id}/revoke",
                content: null);
            var revoked = await ReadAsync<AiKeyDto>(revokeResponse, HttpStatusCode.OK);
            Assert.Equal("Revoked", revoked.Status);
            Assert.Equal(created.Id, revoked.Id);
            Assert.NotNull(revoked.RevokedAt);
            using var revokedKeyResponse = await SendAiAsync(aiClient, HttpMethod.Get, tenant.Slug, "/ai/branches", rotated.Key);
            Assert.Equal(HttpStatusCode.Unauthorized, revokedKeyResponse.StatusCode);
            Assert.Single(
                await ReadAuditsAsync(created.Id),
                record => record.ActionCode == "ai_service_keys.revoked.succeeded");

            using var rotateRevoked = await admin.PostAsync(
                $"/api/v1/admin/tenants/{tenant.TenantId}/ai-keys/{created.Id}/rotate",
                content: null);
            Assert.Equal(HttpStatusCode.Conflict, rotateRevoked.StatusCode);
            Assert.Contains("Ai.KeyRevoked", await rotateRevoked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            var audits = await ReadAuditsAsync(created.Id);
            var serializedAudits = JsonSerializer.Serialize(audits);
            Assert.DoesNotContain(created.Key, serializedAudits, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(rotated.Key, serializedAudits, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ConnectorKeys.Hash(created.Key), serializedAudits, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ConnectorKeys.Hash(rotated.Key), serializedAudits, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task AiKeysAreConfinedToTheirTenantAndTheAiRoutesWithUniformUnauthorized()
        {
            var tenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var admin = await CreateAdminClientAsync();
            using var client = fixture.CreateClient();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Boundary {Guid.NewGuid():N}");

            using var good = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", issued.Key);
            Assert.Equal(HttpStatusCode.OK, good.StatusCode);

            var refusals = new[]
            {
                await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", null),
                await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", "not-a-key"),
                await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", ConnectorKeys.Generate()),
                await SendAiAsync(client, HttpMethod.Get, otherTenant.Slug, "/ai/branches", issued.Key),
            };

            try
            {
                foreach (var refusal in refusals)
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, refusal.StatusCode);
                    var body = await refusal.Content.ReadAsStringAsync();
                    Assert.Equal(AiErrors.ServiceKeyUnauthorizedCode, ReadProblemField(body, "code"));
                }
            }
            finally
            {
                foreach (var refusal in refusals)
                {
                    refusal.Dispose();
                }
            }

            using var nonAi = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/branches", issued.Key);
            Assert.Equal(HttpStatusCode.Unauthorized, nonAi.StatusCode);

            using var adminRoute = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                "/ai/orders",
                issued.Key);
            Assert.Equal(HttpStatusCode.OK, adminRoute.StatusCode);

            using var revoke = await admin.PostAsync(
                $"/api/v1/admin/tenants/{tenant.TenantId}/ai-keys/{issued.Id}/revoke",
                content: null);
            Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
            using var revoked = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", issued.Key);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
            Assert.Equal(
                AiErrors.ServiceKeyUnauthorizedCode,
                ReadProblemField(await revoked.Content.ReadAsStringAsync(), "code"));
        }

        [Fact]
        public async Task AiReadsReturnApprovedFieldsAndChangeNoRows()
        {
            var tenant = fixture.Tenants[0];
            var label = $"AiRead-{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            await flow.ConfigurePrintingAsync(label);

            using var otherBranchResponse = await flow.PostAsync(
                "/branches",
                new
                {
                    name = $"AiRead Other {label}",
                    address = "Other Street",
                    contactPhone = "01000000009",
                    openingHoursSummary = "Daily",
                });
            var otherBranch = await CriticalFlowScenario.ReadAsync<BranchDto>(
                otherBranchResponse,
                HttpStatusCode.Created);

            using var createdResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(2),
                CriticalFlowScenario.NewKey("ai-read"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                createdResponse,
                HttpStatusCode.Created);

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(feed.Items, item => item.OrderNumber == order.OrderNumber);

            var now = DateTimeOffset.UtcNow;
            await BackdateOrderAsync(
                tenant.Slug,
                feedItem.Id,
                now.AddMinutes(-40),
                now.AddMinutes(-30));

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Read {label}");
            using var client = fixture.CreateClient();

            var before = await ReadCountsAsync(tenant.Slug);

            using var branchesResponse = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", issued.Key);
            var branchesBody = await branchesResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, branchesResponse.StatusCode);
            var branches = JsonSerializer.Deserialize<IReadOnlyList<AiBranchDto>>(branchesBody, JsonOptions)!;
            var branch = Assert.Single(branches, item => item.Id == flow.BranchId);
            Assert.Equal($"Critical Flow {label}", branch.Name);
            Assert.Equal("Always open", branch.OpeningHours);
            Assert.Equal("Active", branch.Status);
            Assert.Equal("Active", branch.PrinterStatus);
            var noPrinterBranch = Assert.Single(branches, item => item.Id == otherBranch.Id);
            Assert.Equal("NotConfigured", noPrinterBranch.PrinterStatus);
            Assert.DoesNotContain("acceptingOrders", branchesBody, StringComparison.OrdinalIgnoreCase);

            using var menuResponse = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/menu/items", issued.Key);
            var menuBody = await menuResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, menuResponse.StatusCode);
            var menu = JsonSerializer.Deserialize<IReadOnlyList<AiMenuItemDto>>(menuBody, JsonOptions)!;
            var menuItem = Assert.Single(menu, item => item.Id == flow.ProductId);
            Assert.Equal($"Critical Flow {label} Product", menuItem.Name);
            Assert.NotEqual(Guid.Empty, menuItem.CategoryId);
            Assert.Equal($"Critical Flow {label}", menuItem.CategoryName);
            Assert.Equal(flow.Price, menuItem.Price);
            Assert.Equal("egp", menuItem.Currency);
            Assert.True(menuItem.Active);
            Assert.DoesNotContain("description", menuBody, StringComparison.OrdinalIgnoreCase);

            using var ordersResponse = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}",
                issued.Key);
            var ordersBody = await ordersResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, ordersResponse.StatusCode);
            var orders = JsonSerializer.Deserialize<AiOrderPageDto>(ordersBody, JsonOptions)!;
            var aiOrder = Assert.Single(orders.Items, item => item.Id == feedItem.Id);
            Assert.Equal(flow.BranchId, aiOrder.BranchId);
            Assert.Equal("Pending", aiOrder.Status);
            Assert.Equal(now, aiOrder.SubmittedAt.AddMinutes(40), TimeSpan.FromMinutes(1));
            Assert.True(aiOrder.MinutesWaiting >= 39);
            var line = Assert.Single(aiOrder.Items);
            Assert.Equal(flow.ProductId, line.ProductId);
            Assert.Equal($"Critical Flow {label} Product", line.ProductName);
            Assert.Equal(2, line.Quantity);
            Assert.DoesNotContain("guestDisplayName", ordersBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(flow.GuestName, ordersBody, StringComparison.Ordinal);

            var after = await ReadCountsAsync(tenant.Slug);
            Assert.Equal(before, after);
            Assert.Equal("Pending", await ReadOrderStatusAsync(tenant.Slug, feedItem.Id));
        }

        [Fact]
        public async Task AiOrdersQueryContractRejectsUnknownParametersAndFiltersByStatusDateAndBranch()
        {
            var tenant = fixture.Tenants[0];
            var label = $"AiOrders-{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);

            var orderNumbers = new List<int>();
            for (var index = 0; index < 3; index++)
            {
                using var created = await flow.SubmitOrderAsync(
                    flow.OrderBody(index + 1),
                    CriticalFlowScenario.NewKey($"ai-orders-{index}"),
                    flow.GuestDevice);
                var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                    created,
                    HttpStatusCode.Created);
                orderNumbers.Add(order.OrderNumber);
            }

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var feedItems = feed.Items.Where(item => orderNumbers.Contains(item.OrderNumber)).ToArray();
            Assert.Equal(3, feedItems.Length);
            using var accepted = await flow.PostAsync($"/orders/{feedItems[2].Id}/accept", body: null);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Orders {label}");
            using var client = fixture.CreateClient();

            using var pending = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}",
                issued.Key);
            var pendingPage = await ReadAsync<AiOrderPageDto>(pending, HttpStatusCode.OK);
            Assert.Equal(2, pendingPage.Items.Count);
            Assert.All(pendingPage.Items, item => Assert.Equal("Pending", item.Status));

            using var acceptedFilter = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&status=accepted",
                issued.Key);
            var acceptedPage = await ReadAsync<AiOrderPageDto>(acceptedFilter, HttpStatusCode.OK);
            Assert.Equal(feedItems[2].Id, Assert.Single(acceptedPage.Items).Id);

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var tomorrow = today.AddDays(1);
            using var range = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&from={today:yyyy-MM-dd}&to={tomorrow:yyyy-MM-dd}",
                issued.Key);
            var rangePage = await ReadAsync<AiOrderPageDto>(range, HttpStatusCode.OK);
            Assert.Equal(3, rangePage.Items.Count);

            using var firstPage = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&page=1&pageSize=1",
                issued.Key);
            var firstPageBody = await firstPage.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
            var first = JsonSerializer.Deserialize<AiOrderPageDto>(firstPageBody, JsonOptions)!;
            Assert.Single(first.Items);
            Assert.Equal(1, first.Page);
            Assert.Equal(1, first.PageSize);
            Assert.True(first.HasNextPage);

            using var secondPage = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&page=2&pageSize=1",
                issued.Key);
            var second = await ReadAsync<AiOrderPageDto>(secondPage, HttpStatusCode.OK);
            Assert.Single(second.Items);
            Assert.False(second.HasNextPage);

            var badRequests = new[]
            {
                $"/ai/orders?branch_id={flow.BranchId}&status=Delivering",
                $"/ai/orders?branchId={flow.BranchId}",
                $"/ai/orders?branch_id={flow.BranchId}&date={today:yyyy-MM-dd}",
                $"/ai/orders?branch_id={flow.BranchId}&from={today:yyyy-MM-dd}",
                $"/ai/orders?branch_id={flow.BranchId}&to={tomorrow:yyyy-MM-dd}",
                $"/ai/orders?branch_id={flow.BranchId}&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}",
                $"/ai/orders?branch_id={flow.BranchId}&from={today:yyyy-MM-dd}&to={today.AddDays(367):yyyy-MM-dd}",
                $"/ai/orders?branch_id={flow.BranchId}&pageSize=101",
                $"/ai/orders?branch_id={flow.BranchId}&page=0",
                "/ai/branches?foo=bar",
                "/ai/menu/items?date=2026-01-01",
            };

            foreach (var path in badRequests)
            {
                using var response = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        [Fact]
        public async Task AiOrdersFilterDatesInTheCafeTimeZone()
        {
            var tenant = fixture.Tenants[0];
            var label = $"AiZone-{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);

            var orderNumbers = new List<int>();
            for (var index = 0; index < 2; index++)
            {
                using var created = await flow.SubmitOrderAsync(
                    flow.OrderBody(index + 1),
                    CriticalFlowScenario.NewKey($"ai-zone-{index}"),
                    flow.GuestDevice);
                var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                    created,
                    HttpStatusCode.Created);
                orderNumbers.Add(order.OrderNumber);
            }

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var afterLocalMidnight = feed.Items.Single(item => item.OrderNumber == orderNumbers[0]);
            var beforeLocalMidnight = feed.Items.Single(item => item.OrderNumber == orderNumbers[1]);

            var afterMidnightUtc = new DateTimeOffset(2026, 12, 29, 15, 30, 0, TimeSpan.Zero);
            var beforeMidnightUtc = new DateTimeOffset(2026, 12, 29, 14, 30, 0, TimeSpan.Zero);
            await BackdateOrderAsync(
                tenant.Slug,
                afterLocalMidnight.Id,
                afterMidnightUtc,
                afterMidnightUtc.AddMinutes(5));
            await BackdateOrderAsync(
                tenant.Slug,
                beforeLocalMidnight.Id,
                beforeMidnightUtc,
                beforeMidnightUtc.AddMinutes(5));

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Zone {label}");
            using var client = fixture.CreateClient();

            await SetCafeTimezoneAsync(tenant.Slug, "Asia/Tokyo");
            try
            {
                using var response = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/orders?branch_id={flow.BranchId}&from=2026-12-30&to=2026-12-31",
                    issued.Key);
                var page = await ReadAsync<AiOrderPageDto>(response, HttpStatusCode.OK);
                Assert.Equal(afterLocalMidnight.Id, Assert.Single(page.Items).Id);
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        [Fact]
        public async Task AiOrdersMinutesWaitingUsesRespondedAtForAcceptedOrdersAndNowForPending()
        {
            var tenant = fixture.Tenants[0];
            var label = $"AiWait-{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);

            var orderNumbers = new List<int>();
            for (var index = 0; index < 2; index++)
            {
                using var created = await flow.SubmitOrderAsync(
                    flow.OrderBody(index + 1),
                    CriticalFlowScenario.NewKey($"ai-wait-{index}"),
                    flow.GuestDevice);
                var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                    created,
                    HttpStatusCode.Created);
                orderNumbers.Add(order.OrderNumber);
            }

            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                feedResponse,
                HttpStatusCode.OK);
            var pendingOrder = feed.Items.Single(item => item.OrderNumber == orderNumbers[0]);
            var acceptedOrder = feed.Items.Single(item => item.OrderNumber == orderNumbers[1]);

            using var acceptedResponse = await flow.PostAsync($"/orders/{acceptedOrder.Id}/accept", body: null);
            Assert.Equal(HttpStatusCode.OK, acceptedResponse.StatusCode);

            var now = DateTimeOffset.UtcNow;
            await SetOrderResponseTimesAsync(
                tenant.Slug,
                acceptedOrder.Id,
                now.AddMinutes(-90),
                now.AddMinutes(-60));
            await BackdateOrderAsync(
                tenant.Slug,
                pendingOrder.Id,
                now.AddMinutes(-25),
                now.AddMinutes(30));

            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Wait {label}");
            using var client = fixture.CreateClient();

            using var acceptedQuery = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&status=Accepted",
                issued.Key);
            var acceptedPage = await ReadAsync<AiOrderPageDto>(acceptedQuery, HttpStatusCode.OK);
            var acceptedItem = Assert.Single(acceptedPage.Items, item => item.Id == acceptedOrder.Id);
            Assert.Equal(30, acceptedItem.MinutesWaiting);

            using var pendingQuery = await SendAiAsync(
                client,
                HttpMethod.Get,
                tenant.Slug,
                $"/ai/orders?branch_id={flow.BranchId}&status=Pending",
                issued.Key);
            var pendingPage = await ReadAsync<AiOrderPageDto>(pendingQuery, HttpStatusCode.OK);
            var pendingItem = Assert.Single(pendingPage.Items, item => item.Id == pendingOrder.Id);
            Assert.InRange(pendingItem.MinutesWaiting, 24, 26);
        }

        [Fact]
        public async Task AiPerKeyLimiterReturns429AfterTheWindowBudgetAndIsolatesKeys()
        {
            var tenant = fixture.Tenants[0];
            using var admin = await CreateAdminClientAsync();
            var firstKey = await IssueKeyAsync(admin, tenant.TenantId, $"Limit One {Guid.NewGuid():N}");
            var secondKey = await IssueKeyAsync(admin, tenant.TenantId, $"Limit Two {Guid.NewGuid():N}");
            using var client = fixture.CreateClient();

            for (var attempt = 0; attempt < 120; attempt++)
            {
                using var allowed = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", firstKey.Key);
                Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            }

            using var rejected = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", firstKey.Key);
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            Assert.Contains("Api.RateLimitExceeded", await rejected.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.True(rejected.Headers.Contains("Retry-After"));

            using var otherKey = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, "/ai/branches", secondKey.Key);
            Assert.Equal(HttpStatusCode.OK, otherKey.StatusCode);
        }

        private async Task<HttpClient> CreateAdminClientAsync()
        {
            var client = fixture.CreateClient();
            using var response = await client.PostAsJsonAsync(
                "/api/v1/admin/auth/login",
                new { email = CafeHubAppFixture.SuperAdminEmail, password = CafeHubAppFixture.SuperAdminPassword },
                JsonOptions);
            var tokens = await ReadAsync<AdminTokenDto>(response, HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return client;
        }

        private static async Task<IssuedAiKeyDto> IssueKeyAsync(HttpClient admin, Guid tenantId, string name)
        {
            using var response = await admin.PostAsJsonAsync(
                $"/api/v1/admin/tenants/{tenantId}/ai-keys",
                new { name },
                JsonOptions);
            return await ReadAsync<IssuedAiKeyDto>(response, HttpStatusCode.Created);
        }

        private static async Task<HttpResponseMessage> SendAiAsync(
            HttpClient client,
            HttpMethod method,
            string slug,
            string path,
            string? key)
        {
            using var request = new HttpRequestMessage(method, $"/t/{slug}/api/v1{path}");
            if (key is not null)
            {
                request.Headers.TryAddWithoutValidation("X-AI-Key", key);
            }

            return await client.SendAsync(request);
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

        private static string? ReadProblemField(string body, string field)
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty(field, out var value) ? value.GetString() : null;
        }

        private async Task<List<PlatformAuditRecord>> ReadAuditsAsync(Guid subjectId)
        {
            using var scope = fixture.Services.CreateScope();
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            return await master.PlatformAuditRecords.AsNoTracking()
                .Where(record => record.SubjectId == subjectId)
                .OrderBy(record => record.RecordedAt)
                .ToListAsync();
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

        private async Task<RowCounts> ReadCountsAsync(string slug)
        {
            using var scope = fixture.Services.CreateScope();
            var services = scope.ServiceProvider;
            var db = await CreateTenantDbContextAsync(services, slug);
            var master = services.GetRequiredService<MasterDbContext>();
            return new RowCounts(
                await db.Orders.CountAsync(),
                await db.OrderItems.CountAsync(),
                await db.Branches.CountAsync(),
                await db.Printers.CountAsync(),
                await db.Products.CountAsync(),
                await db.ProductSizes.CountAsync(),
                await db.MenuCategories.CountAsync(),
                await db.CafeSettings.CountAsync(),
                await db.TenantAuditRecords.CountAsync(),
                await master.PlatformAuditRecords.CountAsync(),
                await db.Bills.CountAsync(),
                await db.Payments.CountAsync(),
                await db.WifiVouchers.CountAsync());
        }

        private async Task BackdateOrderAsync(
            string slug,
            Guid orderId,
            DateTimeOffset submittedAt,
            DateTimeOffset responseDeadline)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.Orders
                .Where(order => order.Id == orderId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(order => order.SubmittedAt, submittedAt)
                    .SetProperty(order => order.ResponseDeadline, responseDeadline));
        }

        private async Task SetCafeTimezoneAsync(string slug, string timezone)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.CafeSettings
                .ExecuteUpdateAsync(setters => setters.SetProperty(settings => settings.Timezone, timezone));
        }

        private async Task SetOrderResponseTimesAsync(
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

        private async Task<string> ReadOrderStatusAsync(string slug, Guid orderId)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return (await db.Orders.AsNoTracking().SingleAsync(order => order.Id == orderId)).Status.ToString();
        }

        private sealed record AdminTokenDto(string AccessToken);

        private sealed record IssuedAiKeyDto(
            Guid Id,
            Guid TenantId,
            string Name,
            string Status,
            string Key,
            DateTimeOffset CreatedAt);

        private sealed record AiKeyDto(
            Guid Id,
            Guid TenantId,
            string Name,
            string Status,
            DateTimeOffset CreatedAt,
            DateTimeOffset UpdatedAt,
            DateTimeOffset? RevokedAt);

        private sealed record BranchDto(Guid Id);

        private sealed record AiBranchDto(
            Guid Id,
            string Name,
            string? OpeningHours,
            string Status,
            string PrinterStatus);

        private sealed record AiMenuItemDto(
            Guid Id,
            string Name,
            Guid CategoryId,
            string CategoryName,
            decimal? Price,
            string Currency,
            bool Active);

        private sealed record AiOrderLineDto(Guid? ProductId, string ProductName, int Quantity);

        private sealed record AiOrderDto(
            Guid Id,
            Guid BranchId,
            string Status,
            DateTimeOffset SubmittedAt,
            int MinutesWaiting,
            IReadOnlyList<AiOrderLineDto> Items);

        private sealed record AiOrderPageDto(
            IReadOnlyList<AiOrderDto> Items,
            int Page,
            int PageSize,
            int? TotalCount,
            bool HasNextPage);

        private sealed record RowCounts(
            int Orders,
            int OrderItems,
            int Branches,
            int Printers,
            int Products,
            int ProductSizes,
            int MenuCategories,
            int CafeSettings,
            int TenantAudits,
            int PlatformAudits,
            int Bills,
            int Payments,
            int WifiVouchers);
    }
}
