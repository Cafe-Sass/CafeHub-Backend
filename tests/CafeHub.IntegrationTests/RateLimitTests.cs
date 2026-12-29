using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class RateLimitTests(CafeHubAppFixture fixture)
    {
        private const int AdminAuthPermitLimit = 3;

        [Fact]
        public async Task AdminAuthRejectsAfterTheConfiguredPermitsWhileTheGlobalLimitStaysHigh()
        {
            // A derived host keeps the shared container and lowers one AdminAuth limit for this test only.
            // The application reads this value while it starts, so the host setting must carry it.
            using var limited = fixture.WithWebHostBuilder(builder =>
            {
                builder.UseSetting(
                    "RateLimiting:AdminAuth:PermitLimit",
                    AdminAuthPermitLimit.ToString(CultureInfo.InvariantCulture));
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:AdminAuth:PermitLimit"] =
                            AdminAuthPermitLimit.ToString(CultureInfo.InvariantCulture),
                    }));
            });
            using var client = limited.CreateClient();

            // Tenant authentication shares the AdminAuth policy, so a tenant table is used to read
            // the Global policy on the same host without touching the exhausted AdminAuth window.
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, fixture.Tenants[0], "Rate Limit");

            for (var attempt = 1; attempt <= AdminAuthPermitLimit; attempt++)
            {
                using var allowed = await client.PostAsJsonAsync(
                    "/api/v1/admin/auth/login",
                    new { email = CafeHubAppFixture.SuperAdminEmail, password = "Wr0ng!Passw0rd#2026" });
                Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
            }

            using var rejected = await client.PostAsJsonAsync(
                "/api/v1/admin/auth/login",
                new { email = CafeHubAppFixture.SuperAdminEmail, password = "Wr0ng!Passw0rd#2026" });
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            Assert.Contains(
                "Auth.RateLimitExceeded",
                await rejected.Content.ReadAsStringAsync(),
                StringComparison.Ordinal);

            // The Global policy still has its high limit on the same host, so a guest read passes.
            using var guestRead = await CriticalFlowScenario.SendAsync(
                client,
                HttpMethod.Get,
                flow.Slug,
                $"/guest/qr/{flow.TableCode}",
                body: null);
            Assert.Equal(HttpStatusCode.OK, guestRead.StatusCode);
        }
    }
}
