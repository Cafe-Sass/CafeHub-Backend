using System.Net;
using System.Net.Http.Json;
using CafeHub.Application.Identity.Commands;
using CafeHub.Application.Identity.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class IntegrationFoundationTests(CafeHubAppFixture fixture)
    {
        [Fact]
        public async Task ApplicationStartsAndServesReadyHealthCheck()
        {
            using var client = fixture.CreateClient();

            using var response = await client.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task ProvisionsTwoActiveTenantsThroughTheApplicationFlow()
        {
            Assert.Equal(2, fixture.Tenants.Count);
            Assert.Equal(2, fixture.Tenants.Select(tenant => tenant.Slug).Distinct(StringComparer.Ordinal).Count());

            using var client = fixture.CreateClient();
            foreach (var tenant in fixture.Tenants)
            {
                using (var scope = fixture.Services.CreateScope())
                {
                    var resolver = scope.ServiceProvider.GetRequiredService<ITenantResolver>();
                    var resolved = await resolver.ResolveAsync(tenant.Slug, CancellationToken.None);

                    Assert.True(resolved.IsSuccess, resolved.Error?.Code);
                    Assert.Equal(tenant.TenantId, resolved.Value.TenantId);
                    Assert.Equal(TenantLifecycleStatus.Active, resolved.Value.State);
                }

                using var loginResponse = await client.PostAsJsonAsync(
                    $"/t/{tenant.Slug}/api/v1/auth/login",
                    new LoginTenantUserCommand(tenant.OwnerEmail, CafeHubAppFixture.OwnerPassword));
                Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
                var tokens = await loginResponse.Content.ReadFromJsonAsync<TenantTokenResponse>();
                Assert.NotNull(tokens);
                Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
            }
        }

        [Fact]
        public void BindsExplicitTestRateLimits()
        {
            var adminAuth = fixture.Services.GetRequiredService<AuthRateLimitOptions>();
            var global = fixture.Services.GetRequiredService<GlobalRateLimitOptions>();

            Assert.Equal(CafeHubAppFixture.AdminAuthPermitLimit, adminAuth.PermitLimit);
            Assert.Equal(CafeHubAppFixture.AdminAuthWindowSeconds, adminAuth.WindowSeconds);
            Assert.Equal(CafeHubAppFixture.GlobalPermitLimit, global.PermitLimit);
            Assert.Equal(CafeHubAppFixture.GlobalWindowSeconds, global.WindowSeconds);
        }
    }
}
