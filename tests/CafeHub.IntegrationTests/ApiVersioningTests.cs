using System.Net;
using System.Net.Http.Json;
using CafeHub.Application.Identity.Commands;
using CafeHub.Application.Identity.DTOs;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class ApiVersioningTests(CafeHubAppFixture fixture)
    {
        [Fact]
        public async Task ExistingPlatformAndTenantV1RoutesRemainReachable()
        {
            using var client = fixture.CreateClient();

            using var adminLogin = await client.PostAsJsonAsync(
                "/api/v1/admin/auth/login",
                new { email = CafeHubAppFixture.SuperAdminEmail, password = CafeHubAppFixture.SuperAdminPassword });
            Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

            var tenant = fixture.Tenants[0];
            using var tenantLogin = await client.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v1/auth/login",
                new LoginTenantUserCommand(tenant.OwnerEmail, CafeHubAppFixture.OwnerPassword));
            Assert.Equal(HttpStatusCode.OK, tenantLogin.StatusCode);
            var tokens = await tenantLogin.Content.ReadFromJsonAsync<TenantTokenResponse>();
            Assert.NotNull(tokens);
            Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        }

        [Fact]
        public async Task ExistingAiV1RouteIsMatchedAndRejectsMissingKey()
        {
            var tenant = fixture.Tenants[0];
            using var client = fixture.CreateClient();

            using var response = await client.GetAsync($"/t/{tenant.Slug}/api/v1/ai/branches");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task UnknownVersionsReturnNotFoundAndHealthStaysUnversioned()
        {
            var tenant = fixture.Tenants[0];
            using var client = fixture.CreateClient();

            using var platformUnknown = await client.PostAsJsonAsync(
                "/api/v2/admin/auth/login",
                new { email = CafeHubAppFixture.SuperAdminEmail, password = CafeHubAppFixture.SuperAdminPassword });
            Assert.Equal(HttpStatusCode.NotFound, platformUnknown.StatusCode);

            using var tenantUnknown = await client.PostAsJsonAsync(
                $"/t/{tenant.Slug}/api/v2/auth/login",
                new LoginTenantUserCommand(tenant.OwnerEmail, CafeHubAppFixture.OwnerPassword));
            Assert.Equal(HttpStatusCode.NotFound, tenantUnknown.StatusCode);

            using var live = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);

            using var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        }
    }
}
