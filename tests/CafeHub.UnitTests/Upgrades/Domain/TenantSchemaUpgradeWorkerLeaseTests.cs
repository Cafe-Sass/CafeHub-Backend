using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades;
using CafeHub.Application.Upgrades.Contracts;
using CafeHub.Infrastructure.Upgrades;
using CafeHub.UnitTests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Upgrades.Domain
{
    public sealed class TenantSchemaUpgradeWorkerLeaseTests
    {
        private static readonly DateTimeOffset FixedNow = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
        private static readonly Guid RunId = Guid.CreateVersion7();
        private static readonly Guid TenantId = Guid.CreateVersion7();

        private sealed class LeaseClaimer : ITenantSchemaUpgradeRunClaimer
        {
            public ClaimedTenantSchemaUpgradeRun? Run { get; set; }
            public string? Owner { get; private set; }
            public DateTimeOffset? ExpiresAt { get; private set; }
            public int RenewCalls { get; private set; }

            public Task<Result<ClaimedTenantSchemaUpgradeRun?>> TryClaimNextAsync(
                string workerId,
                DateTimeOffset now,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken)
            {
                if (Run is null || (Owner is not null && ExpiresAt > now))
                {
                    return Task.FromResult(Result.Success<ClaimedTenantSchemaUpgradeRun?>(null));
                }

                Owner = workerId;
                ExpiresAt = now.Add(leaseDuration);
                return Task.FromResult(Result.Success<ClaimedTenantSchemaUpgradeRun?>(Run));
            }

            public Task<Result<bool>> TryRenewAsync(
                Guid runId,
                string workerId,
                DateTimeOffset now,
                TimeSpan leaseDuration,
                CancellationToken cancellationToken)
            {
                RenewCalls++;

                if (Run is null || runId != Run.RunId || Owner != workerId)
                {
                    return Task.FromResult(Result.Success(false));
                }

                ExpiresAt = now.Add(leaseDuration);
                return Task.FromResult(Result.Success(true));
            }
        }

        private sealed class BlockingRunner : ITenantSchemaUpgradeRunner
        {
            public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task RunAsync(
                ClaimedTenantSchemaUpgradeRun claimedRun,
                CancellationToken cancellationToken,
                LeaseHeartbeat? lease = null)
            {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            public void Release() => Gate.TrySetResult();
        }

        private sealed class FakeLogger : ILogger<TenantSchemaUpgradeWorker>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
            }
        }

        private sealed class ScopeFactoryStub : IServiceScopeFactory
        {
            private readonly LeaseClaimer _claimer;
            private readonly BlockingRunner _runner;

            public ScopeFactoryStub(LeaseClaimer claimer, BlockingRunner runner)
            {
                _claimer = claimer;
                _runner = runner;
            }

            public IServiceScope CreateScope() => new ServiceScopeStub(_claimer, _runner);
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
                if (serviceType == typeof(ITenantSchemaUpgradeRunClaimer))
                {
                    return _claimer;
                }

                if (serviceType == typeof(ITenantSchemaUpgradeRunner))
                {
                    return _runner;
                }

                return null;
            }
        }

        private static TenantSchemaUpgradeWorker CreateWorker(
            LeaseClaimer claimer,
            BlockingRunner runner,
            ManualTimeProvider timeProvider)
        {
            var options = new TenantSchemaUpgradeWorkerOptions
            {
                Enabled = true,
                PollIntervalSeconds = 1,
                LeaseSeconds = 30,
                LeaseRenewalSeconds = 10,
                WorkerId = "test-worker",
            };

            return new TenantSchemaUpgradeWorker(
                new ScopeFactoryStub(claimer, runner),
                options,
                new FakeLogger(),
                timeProvider);
        }

        [Fact]
        public async Task Worker_RenewsTheLeaseWhileTheRunExecutes()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = new LeaseClaimer
            {
                Run = new ClaimedTenantSchemaUpgradeRun(RunId, TenantId),
            };
            var runner = new BlockingRunner();
            var worker = CreateWorker(claimer, runner, timeProvider);

            var running = worker.ExecuteOnceAsync(CancellationToken.None);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => claimer.RenewCalls == 1);
            Assert.True(claimer.ExpiresAt > timeProvider.GetUtcNow());

            runner.Release();
            await running;

            var renewalsAfterCompletion = claimer.RenewCalls;
            timeProvider.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(50);
            Assert.Equal(renewalsAfterCompletion, claimer.RenewCalls);
        }

        [Fact]
        public async Task Worker_DoesNotRenewWhenTheRunIsShorterThanTheRenewalInterval()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var claimer = new LeaseClaimer
            {
                Run = new ClaimedTenantSchemaUpgradeRun(RunId, TenantId),
            };
            var runner = new BlockingRunner();
            runner.Release();
            var worker = CreateWorker(claimer, runner, timeProvider);

            await worker.ExecuteOnceAsync(CancellationToken.None);
            timeProvider.Advance(TimeSpan.FromSeconds(60));
            await Task.Delay(50);

            Assert.Equal(0, claimer.RenewCalls);
        }
    }
}
