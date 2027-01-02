using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CafeHub.Application.Identity.DTOs;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.Commands;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.Application.Onboarding.PaymentGateway;
using CafeHub.Application.Plans.Commands;
using CafeHub.Application.Plans.DTOs;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using CafeHub.WebApi.RateLimiting;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CafeHub.IntegrationTests
{
    public sealed class CafeHubAppFixture : WebApplicationFactory<CafeHub.WebApi.Controllers.TableQrLinks>, IAsyncLifetime
    {
        public const string SuperAdminEmail = "superadmin@cafehub.test";
        public const string SuperAdminPassword = "Str0ng!Passw0rd#2026";
        public const string OwnerPassword = "0wner!Passw0rd#2026";
        public const int AdminAuthPermitLimit = 1000;
        public const int AdminAuthWindowSeconds = 60;
        public const int GlobalPermitLimit = 100000;
        public const int GlobalWindowSeconds = 60;
        public const string TestVapidSubject = "mailto:push-tests@cafehub.test";
        public const int MediaMaxBytes = 1048576;
        public const string S3Bucket = "cafehub-media-tests";
        public const string S3AccessKey = "cafehub-test-access";
        public const string S3SecretKey = "cafehub-test-secret-key";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        public static readonly string TestVapidPublicKey = Base64Url([0x04, .. Enumerable.Repeat((byte)0x11, 64)]);
        private static readonly string TestVapidPrivateKey = Base64Url(Enumerable.Repeat((byte)0x22, 32).ToArray());

        private static readonly IReadOnlyList<ProvisionedTenantSpec> TenantSpecs = new[]
        {
            new ProvisionedTenantSpec("nagma-cafe", "owner@nagma.test", "Nagma Cafe"),
            new ProvisionedTenantSpec("qamar-cafe", "owner@qamar.test", "Qamar Cafe"),
        };

        private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("cafehub_master")
            .WithUsername("cafehub")
            .WithPassword("cafehub-integration-test-password")
            .Build();

        private readonly IContainer seaweedFs = new ContainerBuilder("chrislusf/seaweedfs:4.60")
            .WithCommand("server", "-dir=/data", "-s3", "-s3.port=8333", "-s3.config=/config/s3.json")
            .WithResourceMapping(
                Encoding.UTF8.GetBytes(BuildSeaweedS3Configuration()),
                FilePath.Of("/config/s3.json"))
            .WithPortBinding(8333, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(8333))
            .Build();

        private readonly List<ProvisionedTenant> tenants = new();
        private readonly Dictionary<string, string?> previousEnvironment = new(StringComparer.OrdinalIgnoreCase);
        private string masterConnectionString = string.Empty;
        private string adminConnectionString = string.Empty;
        private string s3Endpoint = string.Empty;

        public IReadOnlyList<ProvisionedTenant> Tenants => tenants;

        public FakeWebPushSender PushSender { get; } = new();

        public IReadOnlyCollection<string> TestEnvironmentVariableNames => previousEnvironment.Keys;

        public string Task47DisposableConnectionString
        {
            get
            {
                var builder = new NpgsqlConnectionStringBuilder(adminConnectionString)
                {
                    Database = "cafehub_task47_disposable_integration",
                };
                return builder.ConnectionString;
            }
        }

        public async Task InitializeAsync()
        {
            await postgres.StartAsync();
            await seaweedFs.StartAsync();
            s3Endpoint = $"http://{seaweedFs.Hostname}:{seaweedFs.GetMappedPublicPort(8333)}";
            await CreateMediaBucketAsync();
            masterConnectionString = postgres.GetConnectionString();
            adminConnectionString = new NpgsqlConnectionStringBuilder(masterConnectionString)
            {
                Database = "postgres",
            }.ConnectionString;

            foreach (var setting in BuildConfiguration())
            {
                SetEnvironmentOverride(setting.Key.Replace(":", "__", StringComparison.Ordinal), setting.Value);
            }
            SetEnvironmentOverride("ASPNETCORE_ENVIRONMENT", "Development");

            using var client = CreateClient();
            await ProvisionTenantsAsync(client);
        }

        async Task IAsyncLifetime.DisposeAsync()
        {
            await base.DisposeAsync();
            await seaweedFs.DisposeAsync();
            await postgres.DisposeAsync();
            foreach (var setting in previousEnvironment)
            {
                Environment.SetEnvironmentVariable(setting.Key, setting.Value);
            }
        }

        private async Task CreateMediaBucketAsync()
        {
            var config = new AmazonS3Config
            {
                ServiceURL = s3Endpoint,
                ForcePathStyle = true,
                UseHttp = true,
                AuthenticationRegion = "us-east-1",
            };
            using var client = new AmazonS3Client(
                new BasicAWSCredentials(S3AccessKey, S3SecretKey), config);
            await client.PutBucketAsync(new PutBucketRequest { BucketName = S3Bucket });
        }

        private static string BuildSeaweedS3Configuration() =>
            JsonSerializer.Serialize(new
            {
                identities = new[]
                {
                    new
                    {
                        name = "cafehub-tests",
                        credentials = new[]
                        {
                            new { accessKey = S3AccessKey, secretKey = S3SecretKey },
                        },
                        actions = new[] { "Admin", "Read", "List", "Tagging", "Write" },
                    },
                },
            });

        private void SetEnvironmentOverride(string name, string? value)
        {
            previousEnvironment[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(BuildConfiguration());
            });
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWebPushSender>();
                services.AddSingleton<IWebPushSender>(PushSender);
            });
        }

        public async Task<int> CountPushSubscriptionsAsync(string slug, string endpoint)
        {
            using var scope = Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return await db.PushSubscriptions
                .CountAsync(subscription => subscription.Endpoint == endpoint);
        }

        public async Task RemovePushSubscriptionsAsync(string slug, IEnumerable<string> endpoints)
        {
            var requested = endpoints.ToArray();
            if (requested.Length == 0)
            {
                return;
            }

            using var scope = Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.PushSubscriptions
                .Where(subscription => requested.Contains(subscription.Endpoint))
                .ExecuteDeleteAsync();
        }

        public static async Task<TenantDbContext> CreateTenantDbContextAsync(IServiceProvider services, string slug)
        {
            var resolved = await services.GetRequiredService<ITenantResolver>()
                .ResolveAsync(slug, CancellationToken.None);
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

        private Dictionary<string, string?> BuildConfiguration()
        {
            var master = new NpgsqlConnectionStringBuilder(masterConnectionString);
            var credentialMasterKey = Convert.ToBase64String(
                Encoding.UTF8.GetBytes("cafehub-integration-tests-only-credential-master-key"));

            return new Dictionary<string, string?>
            {
                ["ConnectionStrings:Master"] = masterConnectionString,
                ["Provisioning:AdminConnectionString"] = adminConnectionString,
                ["Provisioning:SchemaInitializer:AdminConnectionString"] = adminConnectionString,
                ["Provisioning:CredentialMasterKey"] = credentialMasterKey,
                ["Provisioning:Worker:Enabled"] = "true",
                ["Provisioning:Worker:PollIntervalSeconds"] = "1",
                ["Provisioning:Worker:LeaseSeconds"] = "30",
                ["Provisioning:Worker:LeaseRenewalSeconds"] = "0",
                ["Provisioning:Retry:MaxAttempts"] = "5",
                ["Provisioning:Retry:BaseSeconds"] = "1",
                ["Provisioning:Retry:MaxSeconds"] = "5",
                ["TenantDatabases:Host"] = master.Host,
                ["TenantDatabases:Port"] = master.Port.ToString(CultureInfo.InvariantCulture),
                ["TenantDatabases:SslMode"] = "Disable",
                ["TenantDatabases:MaxPoolSize"] = "10",
                ["Database:ApplyMasterMigrationsOnStartup"] = "true",
                ["Public:AppBaseUrl"] = "https://localhost",
                ["Jwt:Issuer"] = "CafeHub.IntegrationTests",
                ["Jwt:Audience"] = "cafehub-integration-tests-platform",
                ["Jwt:SigningKey"] = "integration-tests-only-platform-signing-key-0123456789",
                ["Jwt:Tenant:Audience"] = "cafehub-integration-tests-tenant",
                ["Jwt:AccessTokenLifetimeMinutes"] = "15",
                ["Jwt:ClockSkewSeconds"] = "30",
                ["Jwt:Tenant:AccessTokenLifetimeMinutes"] = "15",
                ["RefreshTokens:LifetimeDays"] = "7",
                ["PlatformSeed:SuperAdminEmail"] = SuperAdminEmail,
                ["PlatformSeed:SuperAdminPassword"] = SuperAdminPassword,
                ["Payments:Provider"] = "Mock",
                ["Payments:Mock:Outcome"] = "Succeed",
                ["Payments:Mock:AllowOutsideDevelopment"] = "true",
                ["RateLimiting:AdminAuth:PermitLimit"] = AdminAuthPermitLimit.ToString(CultureInfo.InvariantCulture),
                ["RateLimiting:AdminAuth:WindowSeconds"] = AdminAuthWindowSeconds.ToString(CultureInfo.InvariantCulture),
                ["RateLimiting:Global:PermitLimit"] = GlobalPermitLimit.ToString(CultureInfo.InvariantCulture),
                ["RateLimiting:Global:WindowSeconds"] = GlobalWindowSeconds.ToString(CultureInfo.InvariantCulture),
                ["WebPush:Vapid:Subject"] = TestVapidSubject,
                ["WebPush:Vapid:PublicKey"] = TestVapidPublicKey,
                ["WebPush:Vapid:PrivateKey"] = TestVapidPrivateKey,
                ["Media:Provider"] = "S3",
                ["Media:MaxBytes"] = MediaMaxBytes.ToString(CultureInfo.InvariantCulture),
                ["Media:UploadUrlLifetimeSeconds"] = "300",
                ["Media:CleanupIntervalSeconds"] = "3600",
                ["Media:Local:SigningKey"] = "integration-tests-only-local-signing-key-0123456789",
                ["Media:S3:Endpoint"] = s3Endpoint,
                ["Media:S3:Bucket"] = S3Bucket,
                ["Media:S3:Region"] = "us-east-1",
                ["Media:S3:AccessKey"] = S3AccessKey,
                ["Media:S3:SecretKey"] = S3SecretKey,
                ["Media:S3:ForcePathStyle"] = "true",
            };
        }

        private async Task ProvisionTenantsAsync(HttpClient adminClient)
        {
            using var loginResponse = await adminClient.PostAsJsonAsync(
                "/api/v1/admin/auth/login",
                new { email = SuperAdminEmail, password = SuperAdminPassword },
                JsonOptions);
            var tokens = await ReadSuccessAsync<AdminTokenResponse>(loginResponse, HttpStatusCode.OK);
            adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

            using var planResponse = await adminClient.PostAsJsonAsync(
                "/api/v1/admin/plans",
                new CreatePlanCommand("foundation", "Foundation", true),
                JsonOptions);
            var plan = await ReadSuccessAsync<PlanResponse>(planResponse, HttpStatusCode.Created);

            using var versionResponse = await adminClient.PostAsJsonAsync(
                $"/api/v1/admin/plans/{plan.Id}/versions",
                new CreatePlanVersionCommand(
                    plan.Id,
                    49.00m,
                    "egp",
                    "Monthly",
                    new[] { new PlanEntitlementRequest("staff.max", "10") }),
                JsonOptions);
            var planWithVersion = await ReadSuccessAsync<PlanResponse>(versionResponse, HttpStatusCode.Created);
            var planVersionId = planWithVersion.Versions.Single().PlanVersionId;

            using var publicClient = CreateClient();
            foreach (var spec in TenantSpecs)
            {
                using var registerResponse = await publicClient.PostAsJsonAsync(
                    "/api/v1/onboarding/requests",
                    new RegisterOwnerCommand(
                        spec.OwnerEmail,
                        $"{spec.CafeName} Owner",
                        "01000000001",
                        spec.CafeName,
                        OwnerPassword,
                        spec.Slug,
                        planVersionId),
                    JsonOptions);
                var registration = await ReadSuccessAsync<OwnerRegistrationResponse>(
                    registerResponse,
                    HttpStatusCode.Created);

                using var paymentRequest = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"/api/v1/onboarding/requests/{registration.RequestId}/payments");
                paymentRequest.Headers.Add("Idempotency-Key", $"pay-{spec.Slug}");
                using var paymentResponse = await publicClient.SendAsync(paymentRequest);
                var payment = await ReadSuccessAsync<PaymentOutcomeResponse>(paymentResponse, HttpStatusCode.OK);
                if (payment.State != OnboardingRequestStatus.PaidAwaitingReview)
                {
                    throw new InvalidOperationException(
                        $"Expected paid onboarding request for {spec.Slug} but was {payment.State}.");
                }

                using var approveResponse = await adminClient.PostAsync(
                    $"/api/v1/admin/onboarding-requests/{registration.RequestId}/approve",
                    content: null);
                var approval = await ReadSuccessAsync<ApprovalResponse>(approveResponse, HttpStatusCode.OK);

                await WaitUntilTenantActiveAsync(spec.Slug);
                tenants.Add(new ProvisionedTenant(
                    approval.TenantId,
                    spec.Slug,
                    spec.OwnerEmail,
                    spec.CafeName));
            }
        }

        private async Task WaitUntilTenantActiveAsync(string slug)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(90);
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var scope = Services.CreateScope();
                var resolver = scope.ServiceProvider.GetRequiredService<ITenantResolver>();
                var resolved = await resolver.ResolveAsync(slug, CancellationToken.None);
                if (resolved.IsSuccess && resolved.Value.State == TenantLifecycleStatus.Active)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }

            throw new TimeoutException($"Tenant {slug} did not become Active before the timeout.");
        }

        private static async Task<T> ReadSuccessAsync<T>(
            HttpResponseMessage response,
            HttpStatusCode expectedStatus)
        {
            if (response.StatusCode != expectedStatus)
            {
                var body = await response.Content.ReadAsStringAsync();
                throw new InvalidOperationException(
                    $"Expected HTTP {(int)expectedStatus} but received {(int)response.StatusCode}: {body}");
            }

            return await response.Content.ReadFromJsonAsync<T>(JsonOptions)
                ?? throw new InvalidOperationException($"The response for {typeof(T).Name} was empty.");
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private sealed record ProvisionedTenantSpec(string Slug, string OwnerEmail, string CafeName);
    }

    public sealed record ProvisionedTenant(
        Guid TenantId,
        string Slug,
        string OwnerEmail,
        string CafeName);
}
