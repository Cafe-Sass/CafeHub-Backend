using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Seeding;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedRunnerTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";
        private const string ConnectionString = "Host=localhost;Database=cafehub";

        private static SeedOptions CreateOptions()
        {
            return new SeedOptions
            {
                Enabled = true,
                DemoPassword = ValidPassword,
                AllowedDatabaseHosts = new[] { "localhost" },
            };
        }

        private static SeedRunner CreateRunner(
            IEnumerable<ISeedStep> steps,
            SeedOptions? options = null,
            SeedClock? clock = null,
            SeedSummaryStore? summaries = null,
            ILogger<SeedRunner>? logger = null,
            IEnumerable<ISeedCafeStep>? cafeSteps = null,
            ISeedCafeSessionFactory? sessions = null)
        {
            return new SeedRunner(
                steps,
                cafeSteps ?? Array.Empty<ISeedCafeStep>(),
                sessions ?? new FakeCafeSessionFactory(new FakeSeedSender(new FakeOnboardingStore())),
                new FakeProvisioningWaiter(),
                options ?? CreateOptions(),
                clock ?? new SeedClock(),
                summaries ?? new SeedSummaryStore(),
                new SeedRunState(),
                logger ?? NullLogger<SeedRunner>.Instance);
        }

        [Fact]
        public async Task ASecondRun_ReportsExistsAndCreatesNothingNew()
        {
            var creations = 0;
            var step = new DelegateStep("create-once", () =>
            {
                if (creations > 0)
                {
                    return Result.Success(SeedStepOutcome.Exists());
                }

                creations++;

                return Result.Success(SeedStepOutcome.Created());
            });
            var summaries = new SeedSummaryStore();
            var runner = CreateRunner(new[] { step }, summaries: summaries);

            var first = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            var second = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.Equal(SeedStepStatus.Created, Assert.Single(first.Value.Summary.Steps).Status);
            var secondReport = Assert.Single(second.Value.Summary.Steps);
            Assert.Equal(SeedStepStatus.Exists, secondReport.Status);
            Assert.Null(secondReport.Reason);
            Assert.Equal(1, creations);
            Assert.Same(second.Value.Summary, summaries.Last);
        }

        [Fact]
        public async Task AFailingStep_StopsLaterStepsAndKeepsTheLastSummary()
        {
            var earlierRun = new DelegateStep("earlier", () => Result.Success(SeedStepOutcome.Created()));
            var failing = new DelegateStep(
                "failing",
                () => Result.Failure<SeedStepOutcome>(Error.Failure("Demo.Broken", "the demo state is unusable")));
            var later = new DelegateStep("later", () => Result.Success(SeedStepOutcome.Created()));
            var summaries = new SeedSummaryStore();
            var baseline = await CreateRunner(new[] { earlierRun }, summaries: summaries)
                .RunAsync("Development", ConnectionString, CancellationToken.None);
            var runner = CreateRunner(new ISeedStep[] { earlierRun, failing, later }, summaries: summaries);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("failing", result.Error.Message, StringComparison.Ordinal);
            Assert.Contains("the demo state is unusable", result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(0, later.Executions);
            Assert.Same(baseline.Value.Summary, summaries.Last);
        }

        [Fact]
        public async Task AnUnexpectedStepException_ReturnsASafeSeedStepFailureAndStopsLaterSteps()
        {
            var failing = new ThrowingStep(
                "failing",
                new InvalidOperationException("Host=db;Password=secret;insert failed"));
            var later = new DelegateStep("later", () => Result.Success(SeedStepOutcome.Created()));
            var logger = new RecordingLogger<SeedRunner>();
            var runner = CreateRunner(new ISeedStep[] { failing, later }, logger: logger);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("failing", result.Error.Message, StringComparison.Ordinal);
            Assert.Contains("unexpected error", result.Error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Password", result.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Host=", result.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("insert failed", result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(1, failing.Executions);
            Assert.Equal(0, later.Executions);
            Assert.DoesNotContain(
                logger.Messages,
                message => message.Contains("Password", StringComparison.Ordinal)
                    || message.Contains("Host=", StringComparison.Ordinal));
            var logged = Assert.Single(logger.Exceptions);
            Assert.IsType<InvalidOperationException>(logged);
        }

        [Fact]
        public async Task ASuccessfulRun_ReportsEachStepAndRecordsTheSummary()
        {
            var created = new DelegateStep("created", () => Result.Success(SeedStepOutcome.Created()));
            var skipped = new DelegateStep(
                "skipped",
                () => Result.Success(SeedStepOutcome.Skipped("no printer is registered")));
            var summaries = new SeedSummaryStore();
            var runner = CreateRunner(new ISeedStep[] { created, skipped }, summaries: summaries);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Same(result.Value.Summary, summaries.Last);
            Assert.Equal(new[] { "created", "skipped" }, result.Value.Summary.Steps.Select(report => report.Name));
            Assert.Equal(SeedStepStatus.Skipped, result.Value.Summary.Steps[1].Status);
            Assert.Equal("no printer is registered", result.Value.Summary.Steps[1].Reason);
            Assert.True(result.Value.Summary.CompletedAt >= result.Value.Summary.StartedAt);
        }

        [Fact]
        public async Task TheRunIsRefusedInProductionBeforeAnyStepRuns()
        {
            var step = new DelegateStep("create", () => Result.Success(SeedStepOutcome.Created()));
            var runner = CreateRunner(new[] { step });

            var result = await runner.RunAsync(
                SeedConfigurationKeys.ProductionEnvironmentName,
                ConnectionString,
                CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.ProductionNotAllowedCode, result.Error!.Code);
            Assert.Equal(0, step.Executions);
        }

        [Fact]
        public async Task TheRunIsRefusedWhenSeedingIsDisabled()
        {
            var step = new DelegateStep("create", () => Result.Success(SeedStepOutcome.Created()));
            var options = CreateOptions();
            options.Enabled = false;
            var runner = CreateRunner(new[] { step }, options);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DisabledCode, result.Error!.Code);
            Assert.Equal(0, step.Executions);
        }

        [Fact]
        public async Task AHostOutsideTheAllowList_IsRefusedAndNeverLogged()
        {
            const string Host = "db.production.example";
            var step = new DelegateStep("create", () => Result.Success(SeedStepOutcome.Created()));
            var logger = new RecordingLogger<SeedRunner>();
            var runner = CreateRunner(new[] { step }, logger: logger);

            var result = await runner.RunAsync(
                "Development",
                $"Host={Host};Database=cafehub",
                CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, result.Error!.Code);
            Assert.Equal(0, step.Executions);
            Assert.DoesNotContain(
                logger.Messages,
                message => message.Contains(Host, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task TheDemoPassword_IsNeverLogged()
        {
            var step = new DelegateStep("create", () => Result.Success(SeedStepOutcome.Created()));
            var logger = new RecordingLogger<SeedRunner>();
            var runner = CreateRunner(new[] { step }, logger: logger);

            await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.NotEmpty(logger.Messages);
            Assert.DoesNotContain(
                logger.Messages,
                message => message.Contains(ValidPassword, StringComparison.Ordinal));
        }

        [Fact]
        public async Task TheSeedClockScope_IsDisposedAfterTheRun()
        {
            var step = new DelegateStep("create", () => Result.Success(SeedStepOutcome.Created()));
            var clock = new SeedClock();
            var runner = CreateRunner(new[] { step }, clock: clock);

            await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True((TimeProvider.System.GetUtcNow() - clock.GetUtcNow()).Duration() < TimeSpan.FromSeconds(5));
        }

        private sealed class DelegateStep(string name, Func<Result<SeedStepOutcome>> execute) : ISeedStep
        {
            public int Executions { get; private set; }

            public string Name { get; } = name;

            public Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
            {
                Executions++;

                return Task.FromResult(execute());
            }
        }

        private sealed class ThrowingStep(string name, Exception exception) : ISeedStep
        {
            public int Executions { get; private set; }

            public string Name { get; } = name;

            public Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
            {
                Executions++;

                return Task.FromException<Result<SeedStepOutcome>>(exception);
            }
        }

        private sealed class RecordingLogger<T> : ILogger<T>
        {
            public List<string> Messages { get; } = [];

            public List<Exception?> Exceptions { get; } = [];

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Messages.Add(formatter(state, exception));
                Exceptions.Add(exception);
            }
        }
    }
}
