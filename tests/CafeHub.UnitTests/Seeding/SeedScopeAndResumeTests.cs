using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Seeding;
using CafeHub.Domain.Onboarding;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedScopeAndResumeTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";
        private const string ConnectionString = "Host=localhost;Database=cafehub";

        private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task EachUseCase_RunsInANewScopeAndTheScopeIsDisposed()
        {
            var probe = new ScopeProbe();
            using var provider = new ServiceCollection()
                .AddSingleton(probe)
                .AddScoped<ScopedProbe>()
                .BuildServiceProvider();
            var factory = new SeedScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());

            var first = await factory.RunAsync(
                (resolved, token) => Task.FromResult(resolved.GetRequiredService<ScopedProbe>()),
                CancellationToken.None);
            var second = await factory.RunAsync(
                (resolved, token) => Task.FromResult(resolved.GetRequiredService<ScopedProbe>()),
                CancellationToken.None);

            Assert.NotSame(first, second);
            Assert.Equal(2, probe.Created);
            Assert.Equal(2, probe.Disposed);
        }

        [Fact]
        public async Task TheSeedClock_StillAppliesInsideANewScope()
        {
            var clock = new SeedClock();
            using var provider = new ServiceCollection()
                .AddSingleton(clock)
                .AddSingleton<TimeProvider>(resolved => resolved.GetRequiredService<SeedClock>())
                .BuildServiceProvider();
            var factory = new SeedScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());

            using (clock.BeginScope(Now))
            {
                var observed = await factory.RunAsync(
                    (resolved, token) => Task.FromResult(resolved.GetRequiredService<TimeProvider>().GetUtcNow()),
                    CancellationToken.None);
                var sameInstance = await factory.RunAsync(
                    (resolved, token) => Task.FromResult(
                        ReferenceEquals(resolved.GetRequiredService<TimeProvider>(), clock)),
                    CancellationToken.None);

                Assert.Equal(Now, observed);
                Assert.True(sameInstance);
            }
        }

        [Fact]
        public async Task ASecondRunOnACompleteDatabase_CreatesNothing()
        {
            var (runner, sender) = CreatePlatformPipeline();

            var first = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            var second = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.All(first.Value.Summary.Steps, step => Assert.Equal(SeedStepStatus.Created, step.Status));
            Assert.All(second.Value.Summary.Steps, step => Assert.Equal(SeedStepStatus.Exists, step.Status));
            Assert.Equal(4, sender.RegisterCalls);
            Assert.Equal(3, sender.PayCalls);
            Assert.Equal(2, sender.ApproveCalls);
            Assert.Equal(1, sender.RejectCalls);
        }

        [Fact]
        public async Task APaidRequestAwaitingReview_IsApprovedWithoutChargingAgain()
        {
            var nagmaPlanVersion = Guid.NewGuid();
            var (step, sender, onboarding) = CreateOnboardingStep(nagmaPlanVersion, out var qamarPlanVersion);

            SeedPaid(onboarding, SeedDemoData.NagmaOwnerEmail, SeedDemoData.NagmaSlug, nagmaPlanVersion);
            SeedApproved(onboarding, SeedDemoData.QamarOwnerEmail, SeedDemoData.QamarSlug, qamarPlanVersion);
            SeedRequest(onboarding, SeedDemoData.PendingEmail, SeedDemoData.PendingSlug, nagmaPlanVersion);
            SeedRejected(onboarding, SeedDemoData.RejectedEmail, SeedDemoData.RejectedSlug, qamarPlanVersion);

            var result = await step.ExecuteAsync(CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedStepStatus.Created, result.Value.Status);
            Assert.Equal(0, sender.RegisterCalls);
            Assert.Equal(0, sender.PayCalls);
            Assert.Equal(1, sender.ApproveCalls);
            Assert.Equal(0, sender.RejectCalls);
            Assert.Equal(
                OnboardingRequestStatus.Approved,
                StatusOf(onboarding, SeedDemoData.NagmaOwnerEmail));
        }

        [Fact]
        public async Task ACompleteOnboardingState_IsReportedExistsAndIsNotAdvancedAgain()
        {
            var nagmaPlanVersion = Guid.NewGuid();
            var (step, sender, onboarding) = CreateOnboardingStep(nagmaPlanVersion, out var qamarPlanVersion);

            SeedApproved(onboarding, SeedDemoData.NagmaOwnerEmail, SeedDemoData.NagmaSlug, nagmaPlanVersion);
            SeedApproved(onboarding, SeedDemoData.QamarOwnerEmail, SeedDemoData.QamarSlug, qamarPlanVersion);
            SeedRequest(onboarding, SeedDemoData.PendingEmail, SeedDemoData.PendingSlug, nagmaPlanVersion);
            SeedRejected(onboarding, SeedDemoData.RejectedEmail, SeedDemoData.RejectedSlug, qamarPlanVersion);

            var result = await step.ExecuteAsync(CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedStepStatus.Exists, result.Value.Status);
            Assert.Equal(0, sender.RegisterCalls);
            Assert.Equal(0, sender.PayCalls);
            Assert.Equal(0, sender.ApproveCalls);
            Assert.Equal(0, sender.RejectCalls);
            Assert.Equal(4, onboarding.Requests.Count);
        }

        [Fact]
        public async Task ARejectedExampleAwaitingReview_IsRejectedOnceAndThenExists()
        {
            var nagmaPlanVersion = Guid.NewGuid();
            var (step, sender, onboarding) = CreateOnboardingStep(nagmaPlanVersion, out var qamarPlanVersion);

            SeedApproved(onboarding, SeedDemoData.NagmaOwnerEmail, SeedDemoData.NagmaSlug, nagmaPlanVersion);
            SeedApproved(onboarding, SeedDemoData.QamarOwnerEmail, SeedDemoData.QamarSlug, qamarPlanVersion);
            SeedRequest(onboarding, SeedDemoData.PendingEmail, SeedDemoData.PendingSlug, nagmaPlanVersion);
            SeedPaid(onboarding, SeedDemoData.RejectedEmail, SeedDemoData.RejectedSlug, qamarPlanVersion);

            var first = await step.ExecuteAsync(CancellationToken.None);
            var second = await step.ExecuteAsync(CancellationToken.None);

            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.Equal(SeedStepStatus.Created, first.Value.Status);
            Assert.Equal(SeedStepStatus.Exists, second.Value.Status);
            Assert.Equal(1, sender.RejectCalls);
            Assert.Equal(0, sender.PayCalls);
            Assert.Equal(
                OnboardingRequestStatus.Rejected,
                StatusOf(onboarding, SeedDemoData.RejectedEmail));
        }

        [Fact]
        public async Task AHalfFinishedRun_ResumesOnlyTheRemainingStages()
        {
            var nagmaPlanVersion = Guid.NewGuid();
            var (step, sender, onboarding) = CreateOnboardingStep(nagmaPlanVersion, out _);

            SeedPaid(onboarding, SeedDemoData.NagmaOwnerEmail, SeedDemoData.NagmaSlug, nagmaPlanVersion);

            var first = await step.ExecuteAsync(CancellationToken.None);
            var second = await step.ExecuteAsync(CancellationToken.None);

            Assert.True(first.IsSuccess, first.Error?.Message);
            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.Equal(SeedStepStatus.Created, first.Value.Status);
            Assert.Equal(SeedStepStatus.Exists, second.Value.Status);
            Assert.Equal(3, sender.RegisterCalls);
            Assert.Equal(2, sender.PayCalls);
            Assert.Equal(2, sender.ApproveCalls);
            Assert.Equal(1, sender.RejectCalls);
            Assert.Equal(
                OnboardingRequestStatus.Approved,
                StatusOf(onboarding, SeedDemoData.NagmaOwnerEmail));
            Assert.Equal(
                OnboardingRequestStatus.Approved,
                StatusOf(onboarding, SeedDemoData.QamarOwnerEmail));
            Assert.Equal(
                OnboardingRequestStatus.AwaitingPayment,
                StatusOf(onboarding, SeedDemoData.PendingEmail));
            Assert.Equal(
                OnboardingRequestStatus.Rejected,
                StatusOf(onboarding, SeedDemoData.RejectedEmail));
        }

        [Fact]
        public async Task AFailingStep_StopsLaterStepsAndNamesTheStep()
        {
            var onboarding = new FakeOnboardingStore();
            var sender = new FakeSeedSender(onboarding);
            var scopes = CreateScopes(out var state, sender, onboarding);
            state.NagmaPlanVersionId = Guid.NewGuid();
            state.QamarPlanVersionId = Guid.NewGuid();
            var step = new SeedOnboardingRequestsStep(scopes, CreateOptions(), state);
            var nagma = SeedPaid(
                onboarding,
                SeedDemoData.NagmaOwnerEmail,
                SeedDemoData.NagmaSlug,
                state.NagmaPlanVersionId);
            nagma.Reject(Guid.NewGuid(), Now, "Rejected before the run.");

            var later = new CountingStep("later");
            var runner = new SeedRunner(
                new ISeedStep[] { step, later },
                Array.Empty<ISeedCafeStep>(),
                new FakeCafeSessionFactory(sender),
                new FakeProvisioningWaiter(),
                CreateOptions(),
                new SeedClock(),
                new SeedSummaryStore(),
                state,
                NullLogger<SeedRunner>.Instance);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains(step.Name, result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(0, later.Executions);
            Assert.Single(onboarding.Requests);
        }

        [Fact]
        public async Task TheRunLogs_ContainStepNamesAndNoSecret()
        {
            var logger = new RecordingLogger<SeedRunner>();
            var (runner, _) = CreatePlatformPipeline(logger);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.NotEmpty(logger.Messages);
            Assert.DoesNotContain(
                logger.Messages,
                message => message.Contains(ValidPassword, StringComparison.Ordinal));
            Assert.Contains(
                logger.Messages,
                message => message.Contains("platform-plans", StringComparison.Ordinal));
        }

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

        private static (SeedRunner Runner, FakeSeedSender Sender) CreatePlatformPipeline(
            ILogger<SeedRunner>? logger = null)
        {
            var onboarding = new FakeOnboardingStore();
            var sender = new FakeSeedSender(onboarding);
            var scopes = CreateScopes(out var state, sender, onboarding);
            var options = CreateOptions();

            var runner = new SeedRunner(
                new ISeedStep[]
                {
                    new SeedPlansStep(scopes, state),
                    new SeedOnboardingRequestsStep(scopes, options, state),
                },
                Array.Empty<ISeedCafeStep>(),
                new FakeCafeSessionFactory(sender),
                new FakeProvisioningWaiter(),
                options,
                new SeedClock(),
                new SeedSummaryStore(),
                state,
                logger ?? NullLogger<SeedRunner>.Instance);

            return (runner, sender);
        }

        private static SeedScopeFactory CreateScopes(
            out SeedRunState state,
            FakeSeedSender sender,
            FakeOnboardingStore onboarding)
        {
            state = new SeedRunState();

            var provider = new ServiceCollection()
                .AddSingleton<ISender>(sender)
                .AddSingleton<IOnboardingRequestStore>(onboarding)
                .BuildServiceProvider();

            return new SeedScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        }

        private static (SeedOnboardingRequestsStep Step, FakeSeedSender Sender, FakeOnboardingStore Onboarding)
            CreateOnboardingStep(Guid nagmaPlanVersion, out Guid qamarPlanVersion)
        {
            qamarPlanVersion = Guid.NewGuid();
            var onboarding = new FakeOnboardingStore();
            var sender = new FakeSeedSender(onboarding);
            var scopes = CreateScopes(out var state, sender, onboarding);
            state.NagmaPlanVersionId = nagmaPlanVersion;
            state.QamarPlanVersionId = qamarPlanVersion;

            return (
                new SeedOnboardingRequestsStep(scopes, CreateOptions(), state),
                sender,
                onboarding);
        }

        private static OnboardingRequest SeedRequest(
            FakeOnboardingStore onboarding,
            string email,
            string slug,
            Guid planVersionId)
        {
            var request = OnboardingRequest.CreateForPublicRegistration(
                Guid.NewGuid(),
                planVersionId,
                email,
                "Demo owner",
                null,
                "Demo cafe",
                "seed-password-hash",
                slug,
                Now);
            onboarding.Requests.Add(request);

            return request;
        }

        private static OnboardingRequest SeedPaid(
            FakeOnboardingStore onboarding,
            string email,
            string slug,
            Guid planVersionId)
        {
            var request = SeedRequest(onboarding, email, slug, planVersionId);
            request.TransitionTo(OnboardingRequestStatus.PaidAwaitingReview, Now);

            return request;
        }

        private static OnboardingRequest SeedApproved(
            FakeOnboardingStore onboarding,
            string email,
            string slug,
            Guid planVersionId)
        {
            var request = SeedPaid(onboarding, email, slug, planVersionId);
            request.Approve(Guid.NewGuid(), Now);

            return request;
        }

        private static OnboardingRequest SeedRejected(
            FakeOnboardingStore onboarding,
            string email,
            string slug,
            Guid planVersionId)
        {
            var request = SeedPaid(onboarding, email, slug, planVersionId);
            request.Reject(Guid.NewGuid(), Now, SeedDemoData.RejectedReason);

            return request;
        }

        private static OnboardingRequestStatus StatusOf(FakeOnboardingStore onboarding, string email)
        {
            return onboarding.Requests
                .Single(request => request.OwnerEmail == email.ToLowerInvariant())
                .Status;
        }

        private sealed class ScopeProbe
        {
            public int Created { get; set; }

            public int Disposed { get; set; }
        }

        private sealed class ScopedProbe : IDisposable
        {
            private readonly ScopeProbe probe;

            public ScopedProbe(ScopeProbe probe)
            {
                this.probe = probe;
                probe.Created++;
            }

            public void Dispose()
            {
                probe.Disposed++;
            }
        }

        private sealed class CountingStep(string name) : ISeedStep
        {
            public int Executions { get; private set; }

            public string Name { get; } = name;

            public Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
            {
                Executions++;

                return Task.FromResult(Result.Success(SeedStepOutcome.Created()));
            }
        }

        private sealed class RecordingLogger<T> : ILogger<T>
        {
            public List<string> Messages { get; } = [];

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                Messages.Add(formatter(state, exception));
        }
    }
}
