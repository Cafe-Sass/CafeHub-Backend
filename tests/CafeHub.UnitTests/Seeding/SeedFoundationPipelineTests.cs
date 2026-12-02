using System.Text.Json;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Seeding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedFoundationPipelineTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";
        private const string ConnectionString = "Host=localhost;Database=cafehub";
        private const string AppBaseUrl = "https://app.example.test";

        private static SeedOptions CreateOptions()
        {
            return new SeedOptions
            {
                Enabled = true,
                DemoPassword = ValidPassword,
                AllowedDatabaseHosts = new[] { "localhost" },
                ProvisioningTimeoutSeconds = 60,
            };
        }

        private static IConfiguration CreateConfiguration()
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [SeedConfigurationKeys.PublicAppBaseUrlKey] = AppBaseUrl,
                })
                .Build();
        }

        private static (SeedRunner Runner, FakeSeedSender Sender, SeedSummaryStore Summaries) CreatePipeline(
            SeedOptions? options = null)
        {
            options ??= CreateOptions();
            var onboarding = new FakeOnboardingStore();
            var sender = new FakeSeedSender(onboarding);
            var scopes = CreateScopes(sender, onboarding);
            var sessions = new FakeCafeSessionFactory(sender);
            var state = new SeedRunState();
            var configuration = CreateConfiguration();
            var summaries = new SeedSummaryStore();

            var steps = new ISeedStep[]
            {
                new SeedPlansStep(scopes, state),
                new SeedOnboardingRequestsStep(scopes, options, state),
            };
            var cafeSteps = new ISeedCafeStep[]
            {
                new SeedCafeFoundationStep(
                    options,
                    state),
                new SeedStationsAndTablesStep(state, configuration),
                new SeedCafeSettingsStep(state, configuration),
            };

            var runner = new SeedRunner(
                steps,
                cafeSteps,
                sessions,
                new FakeProvisioningWaiter(),
                options,
                new SeedClock(),
                summaries,
                state,
                NullLogger<SeedRunner>.Instance);

            return (runner, sender, summaries);
        }

        private static FakeSeedScopeFactory CreateScopes(
            FakeSeedSender sender,
            FakeOnboardingStore onboarding)
        {
            var provider = new ServiceCollection()
                .AddSingleton<MediatR.ISender>(sender)
                .AddSingleton<CafeHub.Application.Onboarding.Contracts.IOnboardingRequestStore>(onboarding)
                .BuildServiceProvider();

            return new FakeSeedScopeFactory(provider);
        }

        [Fact]
        public async Task TheWholePipeline_CreatesTheDemoDataAndASecondRunReportsExists()
        {
            var (runner, sender, summaries) = CreatePipeline();

            var first = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            var second = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.All(first.Value.Summary.Steps, step => Assert.Equal(SeedStepStatus.Created, step.Status));
            Assert.All(second.Value.Summary.Steps, step => Assert.Equal(SeedStepStatus.Exists, step.Status));

            Assert.Equal(4, sender.BranchCreations);
            Assert.Equal(10, sender.RoleCreations);
            Assert.Equal(10, sender.StaffCreations);
            Assert.Equal(8, sender.StationCreations);
            Assert.Equal(48, sender.TableCreations);
            Assert.Equal(2, sender.PackageCreations);
            Assert.Equal(40, sender.VoucherCreations);
            Assert.Equal(4, sender.PrinterCreations);
            Assert.Equal(6, sender.RouteCreations);
            Assert.Equal(2, sender.ConnectorCreations);
            Assert.Equal(1, sender.DeviceCreations);

            Assert.Equal(3, first.Value.Secrets.Count);
            Assert.Empty(second.Value.Secrets);
            Assert.Same(second.Value.Summary, summaries.Last);
        }

        [Fact]
        public async Task TheSummary_ListsAccountsByRoleAndEveryTableQrLink()
        {
            var (runner, _, _) = CreatePipeline();

            var first = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            var second = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.True(second.IsSuccess, second.Error?.Message);

            var summary = second.Value.Summary;
            Assert.Equal(SeedDemoData.Cafes.Count, summary.Cafes.Count);

            var nagma = summary.Cafes.Single(cafe => cafe.Slug == SeedDemoData.NagmaSlug);
            Assert.Equal(6, nagma.Accounts.Count);
            Assert.Contains(
                nagma.Accounts,
                account => account.Email == SeedDemoData.NagmaOwnerEmail && account.Role == "Owner");
            Assert.Contains(
                nagma.Accounts,
                account => account.Email == $"head.barista@{SeedDemoData.Nagma.EmailDomain}"
                    && account.Role == "Head of Barista");
            Assert.Equal(2, nagma.Branches.Count);
            Assert.All(nagma.Branches, branch => Assert.Equal(12, branch.Tables.Count));

            var table = nagma.Branches[0].Tables[0];
            Assert.StartsWith($"/t/{SeedDemoData.NagmaSlug}/q/", table.QrPath, StringComparison.Ordinal);
            Assert.StartsWith(
                $"{AppBaseUrl}/t/{SeedDemoData.NagmaSlug}/q/",
                table.QrUrl,
                StringComparison.Ordinal);

            var qamar = summary.Cafes.Single(cafe => cafe.Slug == SeedDemoData.QamarSlug);
            Assert.Equal(2, qamar.WifiVoucherExamples.Count);
            Assert.NotNull(qamar.WifiQrPath);
            Assert.StartsWith($"/t/{SeedDemoData.QamarSlug}/w/", qamar.WifiQrPath, StringComparison.Ordinal);

            Assert.Equal(ValidPassword, second.Value.DemoPassword);
            Assert.DoesNotContain(
                ValidPassword,
                JsonSerializer.Serialize(summary),
                StringComparison.Ordinal);
            Assert.Contains(
                ValidPassword,
                JsonSerializer.Serialize(second.Value),
                StringComparison.Ordinal);
        }

        [Fact]
        public async Task ProvisioningThatDoesNotFinish_StopsTheRunAndNamesTheWorkerOption()
        {
            var options = CreateOptions();
            var onboarding = new FakeOnboardingStore();
            var sender = new FakeSeedSender(onboarding);
            var state = new SeedRunState();
            var timeout = SeedErrors.ProvisioningTimedOut(
                SeedDemoData.NagmaSlug,
                TimeSpan.FromSeconds(options.ProvisioningTimeoutSeconds));
            var sessions = new FakeCafeSessionFactory(sender);
            var step = new SeedCafeFoundationStep(
                options,
                state);
            var runner = new SeedRunner(
                Array.Empty<ISeedStep>(),
                new ISeedCafeStep[] { step },
                sessions,
                new FakeProvisioningWaiter(Result.Failure(timeout)),
                options,
                new SeedClock(),
                new SeedSummaryStore(),
                state,
                NullLogger<SeedRunner>.Instance);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains(
                SeedConfigurationKeys.ProvisioningWorkerEnabledPath,
                result.Error.Message,
                StringComparison.Ordinal);
            Assert.Empty(sessions.OpenedSlugs);
            Assert.Equal(0, sender.BranchCreations);
        }
    }
}
