using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class SecurityBoundaryTests(CafeHubAppFixture fixture)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private static readonly string[] OwnerOnlyPermissions = ["payments.settings.manage"];

        private static readonly string[] BranchStaffPermissions =
        [
            "orders.view",
            "orders.decide",
            "bills.view",
            "payments.cash.confirm",
        ];

        [Fact]
        public async Task DuplicateOnboardingEmailReturnsTheExistingRequestOnlyForTheOriginalPassword()
        {
            var tenant = fixture.Tenants[0];
            using var client = fixture.CreateClient();

            using var firstWrong = await RegisterDuplicateAsync(client, tenant, "Wr0ng!Passw0rd#2026");
            using var secondWrong = await RegisterDuplicateAsync(client, tenant, "0ther!Passw0rd#2026");
            var firstBody = await firstWrong.Content.ReadAsStringAsync();
            var secondBody = await secondWrong.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.Conflict, firstWrong.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, secondWrong.StatusCode);
            Assert.Equal(ReadProblemField(firstBody, "code"), ReadProblemField(secondBody, "code"));
            Assert.Equal(ReadProblemField(firstBody, "detail"), ReadProblemField(secondBody, "detail"));
            Assert.Equal("Onboarding.DuplicateNotVerified", ReadProblemField(firstBody, "code"));
            Assert.DoesNotContain(tenant.OwnerEmail, firstBody, StringComparison.OrdinalIgnoreCase);

            using var correct = await RegisterDuplicateAsync(client, tenant, CafeHubAppFixture.OwnerPassword);
            Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
            var existing = await correct.Content.ReadFromJsonAsync<CriticalFlowScenario.OwnerRegistrationDto>(JsonOptions);
            Assert.NotNull(existing);
            Assert.True(existing.IsDuplicate);
            Assert.NotEqual(Guid.Empty, existing.RequestId);

            using var statusResponse = await client.GetAsync(
                $"/api/v1/onboarding/requests/{existing.RequestId}/status");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        }

        [Fact]
        public async Task BranchScopedStaffCannotReachCafeWideOwnerOnlyOrOtherBranchEndpoints()
        {
            var tenant = fixture.Tenants[0];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, "Boundary");

            using var otherBranchResponse = await flow.PostAsync(
                "/branches",
                new
                {
                    name = "Boundary Other Branch",
                    address = "Boundary Street",
                    contactPhone = "01000000002",
                    openingHoursSummary = "Always open",
                });
            var otherBranch = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.BranchDto>(
                otherBranchResponse,
                HttpStatusCode.Created);

            using var roleResponse = await flow.PostAsync(
                "/roles",
                new
                {
                    name = $"Boundary Captain {Guid.NewGuid():N}",
                    permissionCodes = BranchStaffPermissions,
                });
            var role = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.RoleDto>(
                roleResponse,
                HttpStatusCode.Created);

            // TenantPermissions marks payments.settings.manage OwnerOnly, so a staff grant is refused.
            using var ownerOnlyGrant = await flow.PostAsync(
                "/roles",
                new
                {
                    name = $"Boundary Owner Only {Guid.NewGuid():N}",
                    permissionCodes = OwnerOnlyPermissions,
                });
            Assert.Equal(HttpStatusCode.BadRequest, ownerOnlyGrant.StatusCode);
            Assert.Contains(
                "permissionCodes",
                await ownerOnlyGrant.Content.ReadAsStringAsync(),
                StringComparison.Ordinal);

            var staffEmail = $"captain-{Guid.NewGuid():N}@nagma.test";
            const string StaffPassword = "Captain!Passw0rd#2026";
            using var staffResponse = await flow.PostAsync(
                "/staff",
                new
                {
                    fullName = "Boundary Captain",
                    email = staffEmail,
                    phoneNumber = "01000000003",
                    branchId = flow.BranchId,
                    password = StaffPassword,
                });
            var staff = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.StaffDto>(
                staffResponse,
                HttpStatusCode.Created);

            using var rolesAssigned = await flow.PutAsync(
                $"/staff/{staff.Id}/roles",
                new { roleIds = new[] { role.Id } });
            Assert.Equal(HttpStatusCode.NoContent, rolesAssigned.StatusCode);

            using var staffClient = fixture.CreateClient();
            using var loginResponse = await staffClient.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v1/auth/login",
                new { email = staffEmail, password = StaffPassword },
                JsonOptions);
            var tokens = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.LoginDto>(
                loginResponse,
                HttpStatusCode.OK);
            staffClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

            using var cafeWide = await SendAsync(staffClient, tenant.Slug, HttpMethod.Get, "/wifi/settings", body: null);
            Assert.Equal(HttpStatusCode.Forbidden, cafeWide.StatusCode);

            using var ownerOnly = await SendAsync(staffClient, tenant.Slug, HttpMethod.Get, "/payment-settings", body: null);
            Assert.Equal(HttpStatusCode.Forbidden, ownerOnly.StatusCode);

            using var ownerOnlyWrite = await SendAsync(
                staffClient,
                tenant.Slug,
                HttpMethod.Put,
                "/payment-settings",
                new
                {
                    onlineEnabled = true,
                    methodLabel = "Wallet",
                    paymentLink = "https://example.test/pay",
                    paymentAddress = (string?)null,
                    displayName = (string?)null,
                    concurrencyToken = "0",
                });
            Assert.Equal(HttpStatusCode.Forbidden, ownerOnlyWrite.StatusCode);

            using var otherBranchFeed = await SendAsync(
                staffClient,
                tenant.Slug,
                HttpMethod.Get,
                $"/orders?BranchId={otherBranch.Id}&PageSize=10",
                body: null);
            Assert.Equal(HttpStatusCode.NotFound, otherBranchFeed.StatusCode);

            using var ownBranchFeed = await SendAsync(
                staffClient,
                tenant.Slug,
                HttpMethod.Get,
                $"/orders?BranchId={flow.BranchId}&PageSize=10",
                body: null);
            Assert.Equal(HttpStatusCode.OK, ownBranchFeed.StatusCode);

            using var orderResponse = await flow.SubmitOrderAsync(
                flow.OrderBody(1),
                NewKey("boundary"),
                flow.GuestDevice);
            var order = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.OrderDto>(
                orderResponse,
                HttpStatusCode.Created);

            using var ownerFeedResponse = await flow.GetAsync($"/orders?BranchId={flow.BranchId}&PageSize=100");
            var ownerFeed = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.FeedPageDto>(
                ownerFeedResponse,
                HttpStatusCode.OK);
            var feedItem = Assert.Single(ownerFeed.Items, item => item.OrderNumber == order.OrderNumber);

            using var accepted = await SendAsync(
                staffClient,
                tenant.Slug,
                HttpMethod.Post,
                $"/orders/{feedItem.Id}/accept",
                body: null);
            var decision = await CriticalFlowScenario.ReadAsync<CriticalFlowScenario.DecisionDto>(
                accepted,
                HttpStatusCode.OK);
            Assert.Equal("Accepted", decision.Status);
        }

        private static string ReadProblemField(string body, string name)
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.GetProperty(name).GetString()
                ?? throw new InvalidOperationException($"The problem body did not contain '{name}'.");
        }

        private static async Task<HttpResponseMessage> RegisterDuplicateAsync(
            HttpClient client,
            ProvisionedTenant tenant,
            string password)
        {
            return await client.PostAsJsonAsync(
                "/api/v1/onboarding/requests",
                new
                {
                    ownerEmail = tenant.OwnerEmail,
                    ownerFullName = $"{tenant.CafeName} Owner",
                    ownerPhone = "01000000001",
                    cafeName = tenant.CafeName,
                    password,
                    slug = tenant.Slug,
                    planVersionId = Guid.NewGuid(),
                },
                JsonOptions);
        }

        private static Task<HttpResponseMessage> SendAsync(
            HttpClient client,
            string slug,
            HttpMethod method,
            string path,
            object? body)
        {
            return CriticalFlowScenario.SendAsync(client, method, slug, path, body);
        }
    }
}
