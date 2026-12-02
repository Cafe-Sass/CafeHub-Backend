using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;
using CafeHub.Infrastructure.Provisioning;
using CafeHub.UnitTests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Provisioning.Domain
{
    public sealed class ProvisioningWorkerLeaseTests
    {
        private static readonly DateTimeOffset FixedNow = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);
        private static readonly Guid JobId = Guid.CreateVersion7();
        private static readonly Guid TenantId = Guid.CreateVersion7();

        private sealed class LeaseClaimer : IProvisioningJobClaimer
        {
            private readonly ManualTimeProvider _timeProvider;

            public LeaseClaimer(ManualTimeProvider timeProvider)
            {
                _timeProvider = timeProvider;
            }

            public ClaimedProvisioningJob? Job { get; set; }
            public string? Owner { get; private set; }
            public DateTimeOffset? ExpiresAt { get; private set; }
            public int RenewCalls { get; private set; }
            public int RenewSuccesses { get; private set; }
            public int RemainingRenewExceptions { get; set; }
            public bool LoseOwnership { get; set; }

            public Task<Result<ClaimedProvisioningJob?>> TryClaimNextAsync(
                string workerId,
                DateTimeOffset now,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken)
            {
                if (Job is null || (Owner is not null && ExpiresAt > now))
                {
                    return Task.FromResult(Result.Success<ClaimedProvisioningJob?>(null));
                }

                Owner = workerId;
                ExpiresAt = now.Add(leaseDuration);
                return Task.FromResult(Result.Success<ClaimedProvisioningJob?>(Job));
            }

            public Task<Result<bool>> TryRenewAsync(
                Guid jobId,
                string workerId,
                DateTimeOffset now,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken)
            {
                RenewCalls++;

                if (RemainingRenewExceptions > 0)
                {
                    RemainingRenewExceptions--;
                    throw new InvalidOperationException("transient store failure");
                }

                if (LoseOwnership || Job is null || jobId != Job.JobId || Owner != workerId)
                {
                    return Task.FromResult(Result.Success(false));
                }

                ExpiresAt = now.Add(leaseDuration);
                RenewSuccesses++;
                return Task.FromResult(Result.Success(true));
            }

            public DateTimeOffset Now => _timeProvider.GetUtcNow();
        }

        private sealed class BlockingRunner : IProvisioningJobRunner
        {
            public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public ClaimedProvisioningJob? ObservedJob { get; private set; }
            public LeaseHeartbeat? ObservedLease { get; private set; }
            public Exception? FailureToThrow { get; set; }

            public async Task RunAsync(
                ClaimedProvisioningJob claimedJob,
                CancellationToken cancellationToken,
                LeaseHeartbeat? lease = null)
            {
                ObservedJob = claimedJob;
                ObservedLease = lease;

                if (FailureToThrow is not null)
                {
                    throw FailureToThrow;
                }

                await Gate.Task.WaitAsync(cancellationToken);
            }

            public void Release() => Gate.TrySetResult();
        }

        private sealed class FakeLogger : ILogger<ProvisioningWorker>
        {
            public List<string> Messages { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Messages.Add(formatter(state, exception)!);
            }
        }

        private sealed class ScopeFactoryStub : IServiceScopeFactory
        {
            private readonly LeaseClaimer _claimer;
            private readonly BlockingRunner _runner;
            private readonly Action? _onCreateScope;

            public ScopeFactoryStub(LeaseClaimer claimer, BlockingRunner runner, Action? onCreateScope)
            {
                _claimer = claimer;
                _runner = runner;
                _onCreateScope = onCreateScope;
            }

            public IServiceScope CreateScope()
            {
                _onCreateScope?.Invoke();
                return new ServiceScopeStub(_claimer, _runner);
            }
        }

        private sealed class ServiceScopeStub : IServiceScope
        {
            public ServiceScopeStub(LeaseClaimer claimer, BlockingRunner runner)
            {
                ServiceProvider = new ServiceProviderStub(claimer, runner);
            }

            public IServiceProvider ServiceProvider { get; }

            public void Dispose()
            {
            }
        }

        private sealed class ServiceProviderStub : IServiceProvider
        {
            private readonly LeaseClaimer _claimer;
            private readonly BlockingRunner _runner;

            public ServiceProviderStub(LeaseClaimer claimer, BlockingRunner runner)
            {
                _claimer = claimer;
                _runner = runner;
            }

            public object? GetService(Type serviceType)
            {
                if (serviceType == typeof(IProvisioningJobClaimer))
                {
                    return _claimer;
                }

                if (serviceType == typeof(IProvisioningJobRunner))
                {
                    return _runner;
                }

                return null;
            }
        }

        private static ProvisioningWorkerOptions CreateOptions() =>
            new()
            {
                Enabled = true,
                PollIntervalSeconds = 1,
                LeaseSeconds = 30,
                LeaseRenewalSeconds = 10,
                WorkerId = "test-worker",
            };

        private static ProvisioningWorker CreateWorker(
            LeaseClaimer claimer,
            BlockingRunner runner,
            ManualTimeProvider timeProvider,
            FakeLogger logger,
            Action? onCreateScope = null)
        {
            return new ProvisioningWorker(
                new ScopeFactoryStub(claimer, runner, onCreateScope),
                CreateOptions(),
                logger,
                timeProvider);
        }

        private static LeaseClaimer CreateClaimer(ManualTimeProvider timeProvider)
        {
            return new LeaseClaimer(timeProvider)
            {
                Job = new ClaimedProvisioningJob(JobId, TenantId),
            };
        }

        [Fact]
        public async Task Worker_RenewsTheLeaseWhileTheJobRunsAndASecondClaimIsRefused()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            var runner = new BlockingRunner();
            var logger = new FakeLogger();
            var scopeCount = 0;
            var worker = CreateWorker(claimer, runner, timeProvider, logger, () => scopeCount++);

            var running = worker.ExecuteOnceAsync(CancellationToken.None);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewSuccesses == 1);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewSuccesses == 2);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewSuccesses == 3);

            Assert.Equal(4, scopeCount);

            timeProvider.Advance(TimeSpan.FromSeconds(5));
            Assert.True(claimer.ExpiresAt > claimer.Now);
            var secondClaim = await claimer.TryClaimNextAsync(
                "another-worker",
                claimer.Now,
                TimeSpan.FromSeconds(30),
                CancellationToken.None);

            Assert.Null(secondClaim.Value);

            runner.Release();
            await running;

            var renewalsAfterCompletion = claimer.RenewCalls;
            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(50);
            Assert.Equal(renewalsAfterCompletion, claimer.RenewCalls);
        }

        [Fact]
        public async Task Worker_DoesNotRenewWhenTheJobIsShorterThanTheRenewalInterval()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            var runner = new BlockingRunner();
            runner.Release();
            var logger = new FakeLogger();
            var worker = CreateWorker(claimer, runner, timeProvider, logger);

            await worker.ExecuteOnceAsync(CancellationToken.None);
            timeProvider.Advance(TimeSpan.FromSeconds(60));
            await Task.Delay(50);

            Assert.Equal(0, claimer.RenewCalls);
        }

        [Fact]
        public async Task Worker_RecordsLostOwnershipWithoutCancellingTheJob()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            claimer.LoseOwnership = true;
            var runner = new BlockingRunner();
            var logger = new FakeLogger();
            var worker = CreateWorker(claimer, runner, timeProvider, logger);

            var running = worker.ExecuteOnceAsync(CancellationToken.None);
            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() =>
                runner.ObservedLease is { IsLost: true });

            runner.Release();
            await running;

            Assert.False(running.IsCanceled);
            Assert.True(runner.ObservedLease!.IsLost);
            Assert.Contains(logger.Messages, message =>
                message.Contains(JobId.ToString(), StringComparison.Ordinal));
        }

        [Fact]
        public async Task Worker_KeepsRunningAndRenewsAgainAfterATransientStoreFailure()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            claimer.RemainingRenewExceptions = 1;
            var runner = new BlockingRunner();
            var logger = new FakeLogger();
            var worker = CreateWorker(claimer, runner, timeProvider, logger);

            var running = worker.ExecuteOnceAsync(CancellationToken.None);
            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewCalls == 1);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewSuccesses == 1);

            runner.Release();
            await running;

            Assert.True(runner.ObservedLease!.IsLost == false);
        }

        [Fact]
        public async Task Worker_StopsRenewingWhenTheJobFails()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            var runner = new BlockingRunner { FailureToThrow = new InvalidOperationException("boom") };
            var logger = new FakeLogger();
            var worker = CreateWorker(claimer, runner, timeProvider, logger);

            await worker.ExecuteOnceAsync(CancellationToken.None);

            var renewalsAfterFailure = claimer.RenewCalls;
            timeProvider.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(50);
            Assert.Equal(renewalsAfterFailure, claimer.RenewCalls);
        }

        [Fact]
        public async Task Worker_StopsRenewingWhenTheHostCancelsTheJob()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = CreateClaimer(timeProvider);
            var runner = new BlockingRunner();
            var logger = new FakeLogger();
            var worker = CreateWorker(claimer, runner, timeProvider, logger);
            using var cancellation = new CancellationTokenSource();

            var running = worker.ExecuteOnceAsync(cancellation.Token);
            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewSuccesses == 1);

            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);

            var renewalsAfterCancellation = claimer.RenewCalls;
            timeProvider.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(50);
            Assert.Equal(renewalsAfterCancellation, claimer.RenewCalls);
        }
    }
}
