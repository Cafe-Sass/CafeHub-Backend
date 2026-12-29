using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class PushNotificationTests(CafeHubAppFixture fixture)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private const string StaffPassword = "Staff!Passw0rd#2026";
        private const string P256dh = "cHVzaC10ZXN0LXAyNTZkaC1rZXk";
        private const string Auth = "cHVzaC10ZXN0LWF1dGgta2V5";

        [Fact]
        public async Task VapidKeyIsPublicToAuthenticatedTenantUsersAndRequiresAuthentication()
        {
            var tenant = fixture.Tenants[0];
            using var ownerClient = await LoginAsync(fixture, tenant);

            using var response = await SendAsync(
                ownerClient,
                HttpMethod.Get,
                tenant.Slug,
                "/me/push-subscriptions/vapid-key",
                body: null);

            var body = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain("private", body, StringComparison.OrdinalIgnoreCase);
            var key = JsonSerializer.Deserialize<VapidKeyDto>(body, JsonOptions);
            Assert.NotNull(key);
            Assert.Equal(CafeHubAppFixture.TestVapidPublicKey, key.PublicKey);
            Assert.NotEmpty(key.PublicKey);

            using var anonymousClient = fixture.CreateClient();
            using var anonymousResponse = await anonymousClient.GetAsync(
                $"/t/{tenant.Slug}/api/v1/me/push-subscriptions/vapid-key");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        }

        [Fact]
        public async Task SubscribeUpsertsEndpointReassignsOwnershipAndDeleteIsUniformForNonOwners()
        {
            var tenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, $"Ownership{Guid.NewGuid():N}");
            using var ownerClient = await LoginAsync(fixture, tenant);
            using var otherOwnerClient = await LoginAsync(fixture, otherTenant);
            var endpoint = UniqueEndpoint();

            try
            {
                var first = await SubscribeAsync(ownerClient, tenant.Slug, endpoint);
                var second = await SubscribeAsync(ownerClient, tenant.Slug, endpoint);
                Assert.Equal(first.Id, second.Id);

                var staff = await CreateStaffClientAsync(
                    fixture,
                    flow,
                    tenant,
                    flow.BranchId,
                    ["orders.view"],
                    "Ownership Staff");
                using (staff.Client)
                {
                    var reassigned = await SubscribeAsync(staff.Client, tenant.Slug, endpoint);
                    Assert.Equal(first.Id, reassigned.Id);

                    using var foreignDelete = await SendAsync(
                        otherOwnerClient,
                        HttpMethod.Delete,
                        otherTenant.Slug,
                        $"/me/push-subscriptions/{first.Id}",
                        body: null);
                    Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);

                    using var ownerDelete = await SendAsync(
                        ownerClient,
                        HttpMethod.Delete,
                        tenant.Slug,
                        $"/me/push-subscriptions/{first.Id}",
                        body: null);
                    Assert.Equal(HttpStatusCode.NotFound, ownerDelete.StatusCode);

                    using var staffDelete = await SendAsync(
                        staff.Client,
                        HttpMethod.Delete,
                        tenant.Slug,
                        $"/me/push-subscriptions/{first.Id}",
                        body: null);
                    Assert.Equal(HttpStatusCode.NoContent, staffDelete.StatusCode);
                    Assert.Equal(0, await fixture.CountPushSubscriptionsAsync(tenant.Slug, endpoint));

                    using var secondDelete = await SendAsync(
                        staff.Client,
                        HttpMethod.Delete,
                        tenant.Slug,
                        $"/me/push-subscriptions/{first.Id}",
                        body: null);
                    Assert.Equal(HttpStatusCode.NotFound, secondDelete.StatusCode);
                }
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(tenant.Slug, [endpoint]);
            }
        }

        [Fact]
        public async Task SubscribeRejectsDisallowedEndpointsAndIncompleteKeys()
        {
            var tenant = fixture.Tenants[0];
            using var ownerClient = await LoginAsync(fixture, tenant);
            var endpoint = UniqueEndpoint();

            try
            {
                using var disallowed = await SendAsync(
                    ownerClient,
                    HttpMethod.Post,
                    tenant.Slug,
                    "/me/push-subscriptions",
                    new
                    {
                        endpoint = "https://evil.example/push",
                        keys = new { p256dh = P256dh, auth = Auth },
                    });
                Assert.Equal(HttpStatusCode.BadRequest, disallowed.StatusCode);

                using var incomplete = await SendAsync(
                    ownerClient,
                    HttpMethod.Post,
                    tenant.Slug,
                    "/me/push-subscriptions",
                    new { endpoint });
                Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
                Assert.Equal(0, await fixture.CountPushSubscriptionsAsync(tenant.Slug, endpoint));

                using var missing = await SendAsync(
                    ownerClient,
                    HttpMethod.Delete,
                    tenant.Slug,
                    $"/me/push-subscriptions/{Guid.NewGuid()}",
                    body: null);
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(tenant.Slug, [endpoint]);
            }
        }

        [Fact]
        public async Task GuestOrderDeliversPayloadOnlyToOwnerAndEligibleBranchStaff()
        {
            var tenant = fixture.Tenants[0];
            var label = $"Recipients{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var ownerClient = await LoginAsync(fixture, tenant);
            var ownerEndpoint = UniqueEndpoint();
            var eligibleEndpoint = UniqueEndpoint();
            var otherBranchEndpoint = UniqueEndpoint();
            var revokedEndpoint = UniqueEndpoint();
            var deactivatedEndpoint = UniqueEndpoint();

            try
            {
                await SubscribeAsync(ownerClient, tenant.Slug, ownerEndpoint);

                using var otherBranchResponse = await flow.PostAsync(
                    "/branches",
                    new
                    {
                        name = $"Other Branch {Guid.NewGuid():N}",
                        address = "Other Street",
                        contactPhone = "01000000002",
                        openingHoursSummary = "Always open",
                    });
                var otherBranch = await ReadAsync<BranchDto>(otherBranchResponse, HttpStatusCode.Created);

                var eligibleStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, flow.BranchId, ["orders.view"], "Eligible Staff");
                var otherBranchStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, otherBranch.Id, ["orders.view"], "Other Branch Staff");
                var revokedStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, flow.BranchId, ["orders.view"], "Revoked Staff");
                var deactivatedStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, flow.BranchId, ["orders.view"], "Deactivated Staff");

                using (eligibleStaff.Client)
                using (otherBranchStaff.Client)
                using (revokedStaff.Client)
                using (deactivatedStaff.Client)
                {
                    await SubscribeAsync(eligibleStaff.Client, tenant.Slug, eligibleEndpoint);
                    await SubscribeAsync(otherBranchStaff.Client, tenant.Slug, otherBranchEndpoint);
                    await SubscribeAsync(revokedStaff.Client, tenant.Slug, revokedEndpoint);
                    await SubscribeAsync(deactivatedStaff.Client, tenant.Slug, deactivatedEndpoint);

                    using var revokeResponse = await flow.PutAsync(
                        $"/staff/{revokedStaff.Id}/permissions",
                        new { permissionCodes = Array.Empty<string>() });
                    Assert.Equal(HttpStatusCode.NoContent, revokeResponse.StatusCode);
                    using var deactivateResponse = await flow.PostOnSlugAsync(
                        tenant.Slug,
                        $"/staff/{deactivatedStaff.Id}/deactivate");
                    Assert.Equal(HttpStatusCode.OK, deactivateResponse.StatusCode);

                    var orderId = await SubmitOrderAndGetIdAsync(flow, NewKey("recipients"));
                    var sentinelOrderId = await SubmitOrderAndGetIdAsync(flow, NewKey("recipients-sentinel"));

                    await fixture.PushSender.WaitForAsync(push =>
                        push.Endpoint == ownerEndpoint && ReadOrderId(push.Payload) == sentinelOrderId);

                    var sentToFirstOrder = fixture.PushSender.Sent
                        .Where(push => ReadOrderId(push.Payload) == orderId)
                        .ToArray();
                    Assert.Equal(
                        new[] { eligibleEndpoint, ownerEndpoint }.OrderBy(value => value, StringComparer.Ordinal),
                        sentToFirstOrder.Select(push => push.Endpoint).OrderBy(value => value, StringComparer.Ordinal));
                    var ownerPush = Assert.Single(sentToFirstOrder, push => push.Endpoint == ownerEndpoint);
                    var eligiblePush = Assert.Single(sentToFirstOrder, push => push.Endpoint == eligibleEndpoint);
                    Assert.Equal(ownerPush.Payload, eligiblePush.Payload);
                    AssertOrderPayload(ownerPush.Payload, orderId, flow.BranchId);
                    Assert.DoesNotContain(flow.GuestName, ownerPush.Payload, StringComparison.Ordinal);
                    Assert.DoesNotContain(flow.GuestDevice, ownerPush.Payload, StringComparison.Ordinal);
                    Assert.DoesNotContain(P256dh, ownerPush.Payload, StringComparison.Ordinal);
                    Assert.DoesNotContain(Auth, ownerPush.Payload, StringComparison.Ordinal);
                }
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(
                    tenant.Slug,
                    [ownerEndpoint, eligibleEndpoint, otherBranchEndpoint, revokedEndpoint, deactivatedEndpoint]);
            }
        }

        [Fact]
        public async Task StationScopedStaffReceiveOnlyOrdersRoutedToTheirStation()
        {
            var tenant = fixture.Tenants[0];
            var label = $"Stations{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var ownerClient = await LoginAsync(fixture, tenant);
            var ownerEndpoint = UniqueEndpoint();
            var stationOneEndpoint = UniqueEndpoint();
            var stationTwoEndpoint = UniqueEndpoint();

            try
            {
                var printing = await flow.ConfigurePrintingAsync(label);
                using var stationTwoResponse = await flow.PostAsync(
                    $"/branches/{flow.BranchId}/stations",
                    new { name = $"Station Two {Guid.NewGuid():N}", sortOrder = 2 });
                var stationTwo = await ReadAsync<StationDto>(stationTwoResponse, HttpStatusCode.Created);

                var stationOneStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, flow.BranchId, ["orders.view"], "Station One Staff");
                var stationTwoStaff = await CreateStaffClientAsync(
                    fixture, flow, tenant, flow.BranchId, ["orders.view"], "Station Two Staff");

                using (stationOneStaff.Client)
                using (stationTwoStaff.Client)
                {
                    using var assignOne = await flow.PutAsync(
                        $"/staff/{stationOneStaff.Id}/stations",
                        new { stationIds = new[] { printing.StationId } });
                    Assert.Equal(HttpStatusCode.NoContent, assignOne.StatusCode);
                    using var assignTwo = await flow.PutAsync(
                        $"/staff/{stationTwoStaff.Id}/stations",
                        new { stationIds = new[] { stationTwo.Id } });
                    Assert.Equal(HttpStatusCode.NoContent, assignTwo.StatusCode);

                    await SubscribeAsync(ownerClient, tenant.Slug, ownerEndpoint);
                    await SubscribeAsync(stationOneStaff.Client, tenant.Slug, stationOneEndpoint);
                    await SubscribeAsync(stationTwoStaff.Client, tenant.Slug, stationTwoEndpoint);

                    var orderId = await SubmitOrderAndGetIdAsync(flow, NewKey("stations"));
                    var sentinelOrderId = await SubmitOrderAndGetIdAsync(flow, NewKey("stations-sentinel"));
                    await fixture.PushSender.WaitForAsync(push =>
                        push.Endpoint == ownerEndpoint && ReadOrderId(push.Payload) == sentinelOrderId);

                    var sentToFirstOrder = fixture.PushSender.Sent
                        .Where(push => ReadOrderId(push.Payload) == orderId)
                        .Select(push => push.Endpoint)
                        .OrderBy(value => value, StringComparer.Ordinal);
                    Assert.Equal(
                        new[] { stationOneEndpoint, ownerEndpoint }.OrderBy(value => value, StringComparer.Ordinal),
                        sentToFirstOrder);
                    Assert.DoesNotContain(stationTwoEndpoint, sentToFirstOrder);
                }
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(
                    tenant.Slug,
                    [ownerEndpoint, stationOneEndpoint, stationTwoEndpoint]);
            }
        }

        [Fact]
        public async Task GoneAndExpiredSubscriptionsAreRemoved()
        {
            var tenant = fixture.Tenants[0];
            var label = $"Cleanup{Guid.NewGuid():N}";
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var ownerClient = await LoginAsync(fixture, tenant);
            var goneEndpoint = UniqueEndpoint();
            var expiredEndpoint = UniqueEndpoint();

            try
            {
                var goneSubscription = await SubscribeAsync(ownerClient, tenant.Slug, goneEndpoint);
                fixture.PushSender.MarkGone(goneEndpoint);
                await SubscribeAsync(ownerClient, tenant.Slug, expiredEndpoint, expirationTime: 1);
                Assert.Equal(1, await fixture.CountPushSubscriptionsAsync(tenant.Slug, expiredEndpoint));

                var orderId = await SubmitOrderAndGetIdAsync(flow, NewKey("cleanup"));
                await fixture.PushSender.WaitForAsync(push =>
                    push.Endpoint == goneEndpoint && ReadOrderId(push.Payload) == orderId);

                await WaitUntilAsync(
                    async () =>
                        await fixture.CountPushSubscriptionsAsync(tenant.Slug, goneEndpoint) == 0
                        && await fixture.CountPushSubscriptionsAsync(tenant.Slug, expiredEndpoint) == 0,
                    "The gone and expired push subscriptions were not removed.");
                Assert.DoesNotContain(
                    fixture.PushSender.Sent,
                    push => push.Endpoint == expiredEndpoint && ReadOrderId(push.Payload) == orderId);
                Assert.NotEqual(Guid.Empty, goneSubscription.Id);
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(tenant.Slug, [goneEndpoint, expiredEndpoint]);
            }
        }

        [Fact]
        public async Task OrderSubmissionSucceedsWhenPushDeliveryFails()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, $"Failure{Guid.NewGuid():N}");
            using var ownerClient = await LoginAsync(fixture, tenant);
            var endpoint = UniqueEndpoint();

            try
            {
                await SubscribeAsync(ownerClient, tenant.Slug, endpoint);
                fixture.PushSender.ThrowOnSend = true;

                var orderId = await SubmitOrderAndGetIdAsync(flow, NewKey("failure"));
                await fixture.PushSender.WaitForAsync(push =>
                    push.Endpoint == endpoint && ReadOrderId(push.Payload) == orderId);
                Assert.Equal(1, await fixture.CountPushSubscriptionsAsync(tenant.Slug, endpoint));
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(tenant.Slug, [endpoint]);
            }
        }

        [Fact]
        public async Task NewWifiOrderDeliversTheSubmittedPushPayload()
        {
            var tenant = fixture.Tenants[0];
            var label = $"W{Guid.NewGuid():N}"[..12];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var ownerClient = await LoginAsync(fixture, tenant);
            var endpoint = UniqueEndpoint();

            try
            {
                var wifi = await flow.ConfigureWifiAsync(label, voucherCount: 1);
                await SubscribeAsync(ownerClient, tenant.Slug, endpoint);
                using var orderResponse = await flow.SubmitWifiOrderAsync(
                    wifi.WifiCode,
                    wifi.PackageId,
                    flow.GuestName,
                    NewKey("wifi"));
                var order = await ReadAsync<OrderDto>(orderResponse, HttpStatusCode.Created);
                var orderId = await FindOrderIdAsync(flow, order.OrderNumber);

                var push = await fixture.PushSender.WaitForAsync(candidate =>
                    candidate.Endpoint == endpoint && ReadOrderId(candidate.Payload) == orderId);
                AssertOrderPayload(push.Payload, orderId, flow.BranchId);
                Assert.DoesNotContain(flow.GuestName, push.Payload, StringComparison.Ordinal);
            }
            finally
            {
                fixture.PushSender.Reset();
                await fixture.RemovePushSubscriptionsAsync(tenant.Slug, [endpoint]);
            }
        }

        private static string UniqueEndpoint() => $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}";

        private static async Task<PushSubscriptionDto> SubscribeAsync(
            HttpClient client,
            string slug,
            string endpoint,
            long? expirationTime = null)
        {
            using var response = await SendAsync(
                client,
                HttpMethod.Post,
                slug,
                "/me/push-subscriptions",
                new
                {
                    endpoint,
                    expirationTime,
                    keys = new { p256dh = P256dh, auth = Auth },
                });
            var subscription = await ReadAsync<PushSubscriptionDto>(response, HttpStatusCode.Created);
            Assert.NotEqual(Guid.Empty, subscription.Id);
            return subscription;
        }

        private async Task<(HttpClient Client, Guid Id, string Email)> CreateStaffClientAsync(
            CafeHubAppFixture fixture,
            CriticalFlowScenario flow,
            ProvisionedTenant tenant,
            Guid branchId,
            string[] permissionCodes,
            string fullName)
        {
            var email = $"push-{Guid.NewGuid():N}@nagma.test";
            using var staffResponse = await flow.PostAsync(
                "/staff",
                new
                {
                    fullName,
                    email,
                    phoneNumber = "01000000003",
                    branchId,
                    password = StaffPassword,
                });
            var staff = await ReadAsync<StaffDto>(staffResponse, HttpStatusCode.Created);

            using var permissionsResponse = await flow.PutAsync(
                $"/staff/{staff.Id}/permissions",
                new { permissionCodes });
            Assert.Equal(HttpStatusCode.NoContent, permissionsResponse.StatusCode);

            var client = fixture.CreateClient();
            using var loginResponse = await client.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v1/auth/login",
                new { email, password = StaffPassword },
                JsonOptions);
            var tokens = await ReadAsync<LoginDto>(loginResponse, HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return (client, staff.Id, email);
        }

        private static async Task<Guid> SubmitOrderAndGetIdAsync(CriticalFlowScenario flow, string key)
        {
            using var response = await flow.SubmitOrderAsync(flow.OrderBody(1), key, flow.GuestDevice);
            var order = await ReadAsync<OrderDto>(response, HttpStatusCode.Created);
            return await FindOrderIdAsync(flow, order.OrderNumber);
        }

        private static async Task<Guid> FindOrderIdAsync(CriticalFlowScenario flow, int orderNumber)
        {
            using var feedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var feed = await ReadAsync<FeedPageDto>(feedResponse, HttpStatusCode.OK);
            return Assert.Single(feed.Items, item => item.OrderNumber == orderNumber).Id;
        }

        private static Guid ReadOrderId(string payload)
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.GetProperty("orderId").GetGuid();
        }

        private static void AssertOrderPayload(string payload, Guid orderId, Guid branchId)
        {
            using var document = JsonDocument.Parse(payload);
            var names = document.RootElement.EnumerateObject()
                .Select(property => property.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(["branchId", "orderId", "type"], names);
            Assert.Equal("order.submitted", document.RootElement.GetProperty("type").GetString());
            Assert.Equal(orderId, document.RootElement.GetProperty("orderId").GetGuid());
            Assert.Equal(branchId, document.RootElement.GetProperty("branchId").GetGuid());
        }

        private static async Task WaitUntilAsync(Func<Task<bool>> condition, string message)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            while (DateTimeOffset.UtcNow < deadline)
            {
                if (await condition())
                {
                    return;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException(message);
        }

        private sealed record PushSubscriptionDto(Guid Id);

        private sealed record VapidKeyDto(string PublicKey);
    }
}
