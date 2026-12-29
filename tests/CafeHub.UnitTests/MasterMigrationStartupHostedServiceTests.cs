using CafeHub.Application;
using CafeHub.Application.Database;
using CafeHub.Infrastructure;
using CafeHub.WebApi;
using CafeHub.WebApi.Database;
using CafeHub.WebApi.Seeding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests
{
    public sealed class MasterMigrationStartupHostedServiceTests
    {
        [Fact]
        public async Task StartAsync_WhenDisabled_DoesNotResolveTheApplier()
        {
            using var provider = new ServiceCollection()
                .AddLogging()
                .BuildServiceProvider();
            var logger = new FakeLogger<MasterMigrationStartupHostedService>();
            var service = new MasterMigrationStartupHostedService(
                provider.GetRequiredService<IServiceScopeFactory>(),
                new MasterMigrationOptions(),
                logger);

            await service.StartAsync(CancellationToken.None);
        }

        [Fact]
        public async Task StartAsync_WhenApplierFails_FailsHostStartWithoutStartingLaterServicesOrLoggingSecrets()
        {
            const string connectionString = "Host=secret.example;Password=very-secret";
            var events = new List<string>();
            var logger = new FakeLogger<MasterMigrationStartupHostedService>();
            using var host = CreateHost(
                new MasterMigrationOptions { ApplyOnStartup = true },
                new FailingApplier(connectionString),
                events,
                logger,
                "SuperAdminSeedingHostedService");

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => host.StartAsync(CancellationToken.None));

            Assert.Contains(MasterMigrationErrorCodes.ApplyFailed, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(connectionString, exception.ToString(), StringComparison.Ordinal);
            Assert.Empty(events);
            Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
            Assert.DoesNotContain(logger.Entries, entry => entry.Message.Contains(connectionString, StringComparison.Ordinal));
        }

        [Fact]
        public async Task StartAsync_RunsBeforeSuperAdminSeedingAndMasterDependentWorkers()
        {
            var events = new List<string>();
            using var host = CreateHost(
                new MasterMigrationOptions { ApplyOnStartup = true },
                new RecordingApplier(events),
                events,
                new FakeLogger<MasterMigrationStartupHostedService>(),
                "SuperAdminSeedingHostedService",
                "ProvisioningWorker",
                "TenantSchemaUpgradeWorker",
                "TenantSchemaReconciliationWorker",
                "NotificationRetryWorker");

            await host.StartAsync(CancellationToken.None);
            await host.StopAsync(CancellationToken.None);

            Assert.Equal(
                [
                    "MasterMigrationApplier",
                    "SuperAdminSeedingHostedService",
                    "ProvisioningWorker",
                    "TenantSchemaUpgradeWorker",
                    "TenantSchemaReconciliationWorker",
                    "NotificationRetryWorker",
                ],
                events);
        }

        [Fact]
        public void CafeHubHostedServices_RegisterMasterMigrationsBeforeSeedingAndWorkers()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "https://issuer.cafehub.test",
                    ["Jwt:Audience"] = "cafehub-api",
                    ["Jwt:SigningKey"] = "0123456789abcdef0123456789abcdef",
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddApplication(configuration);
            services.AddMasterMigrationStartup();
            services.AddInfrastructure(configuration);
            services.AddSuperAdminSeeding();

            using var provider = services.BuildServiceProvider();
            var hostedServiceNames = provider.GetServices<IHostedService>()
                .Select(service => service.GetType().Name)
                .ToArray();

            Assert.Equal(
                [
                    "MasterMigrationStartupHostedService",
                    "ProvisioningWorker",
                    "TenantSchemaUpgradeWorker",
                    "TenantSchemaReconciliationWorker",
                    "WebPushDeliveryWorker",
                    "NotificationRetryWorker",
                    "SuperAdminSeedingHostedService",
                ],
                hostedServiceNames);
        }

        [Fact]
        public void AddMasterMigrationStartup_RegistersTheHostedService()
        {
            var services = new ServiceCollection();

            services.AddMasterMigrationStartup();

            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
        }

        private static IHost CreateHost(
            MasterMigrationOptions options,
            IMasterMigrationApplier applier,
            List<string> events,
            FakeLogger<MasterMigrationStartupHostedService> logger,
            params string[] laterServices)
        {
            return new HostBuilder()
                .ConfigureServices(services =>
                {
                    services.AddLogging();
                    services.AddSingleton(options);
                    services.AddScoped(_ => applier);
                    services.AddSingleton<ILogger<MasterMigrationStartupHostedService>>(logger);
                    services.AddMasterMigrationStartup();
                    foreach (var serviceName in laterServices)
                    {
                        services.AddSingleton<IHostedService>(new RecordingHostedService(serviceName, events));
                    }
                })
                .Build();
        }

        private sealed class RecordingApplier(List<string> events) : IMasterMigrationApplier
        {
            public Task<MasterMigrationApplyResult> ApplyAsync(CancellationToken cancellationToken)
            {
                events.Add("MasterMigrationApplier");
                return Task.FromResult(new MasterMigrationApplyResult(0, 0, null));
            }
        }

        private sealed class FailingApplier(string message) : IMasterMigrationApplier
        {
            public Task<MasterMigrationApplyResult> ApplyAsync(CancellationToken cancellationToken) =>
                Task.FromException<MasterMigrationApplyResult>(new InvalidOperationException(message));
        }

        private sealed class RecordingHostedService(string serviceName, List<string> events) : IHostedService
        {
            public Task StartAsync(CancellationToken cancellationToken)
            {
                events.Add(serviceName);
                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        }
    }
}
