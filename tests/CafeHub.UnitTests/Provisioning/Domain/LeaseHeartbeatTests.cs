using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.UnitTests.TestSupport;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Provisioning.Domain
{
    public sealed class LeaseHeartbeatTests
    {
        private static readonly DateTimeOffset FixedNow = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);
        private static readonly Guid ClaimId = Guid.CreateVersion7();

        private sealed class CapturingLogger : ILogger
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
                Messages.Add(formatter(state, exception));
            }
        }

        private static LeaseHeartbeat Start(
            ManualTimeProvider timeProvider,
            Func<CancellationToken, Task<Result<bool>>> renew,
            CapturingLogger logger)
        {
            return LeaseHeartbeat.Start(
                ClaimId,
                "worker-1",
                TimeSpan.FromSeconds(10),
                timeProvider,
                renew,
                logger);
        }

        [Fact]
        public async Task Start_DoesNotRenewBeforeTheFirstInterval()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var renewals = 0;
            var logger = new CapturingLogger();
            await using var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    renewals++;
                    return Task.FromResult(Result.Success(true));
                },
                logger);

            timeProvider.Advance(TimeSpan.FromSeconds(9));

            Assert.Equal(0, renewals);
            Assert.False(heartbeat.IsLost);
        }

        [Fact]
        public async Task Start_RenewsOnEveryTick()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var renewals = 0;
            var logger = new CapturingLogger();
            await using var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    Interlocked.Increment(ref renewals);
                    return Task.FromResult(Result.Success(true));
                },
                logger);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref renewals) == 1);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref renewals) == 2);

            Assert.False(heartbeat.IsLost);
        }

        [Fact]
        public async Task Start_RecordsLostOwnershipAndStopsRenewing()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var renewals = 0;
            var logger = new CapturingLogger();
            await using var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    Interlocked.Increment(ref renewals);
                    return Task.FromResult(Result.Success(false));
                },
                logger);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => heartbeat.IsLost);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(50);

            Assert.Equal(1, Volatile.Read(ref renewals));
            Assert.Contains(logger.Messages, message =>
                message.Contains(ClaimId.ToString(), StringComparison.Ordinal));
        }

        [Fact]
        public async Task Start_RetriesAfterATransientFailure()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var attempts = 0;
            var logger = new CapturingLogger();
            await using var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    if (Interlocked.Increment(ref attempts) == 1)
                    {
                        throw new InvalidOperationException("transient store failure");
                    }

                    return Task.FromResult(Result.Success(true));
                },
                logger);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref attempts) == 1);

            Assert.False(heartbeat.IsLost);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref attempts) == 2);

            Assert.False(heartbeat.IsLost);
            Assert.Contains(logger.Messages, message =>
                message.Contains("InvalidOperationException", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Start_RetriesAfterARenewalResultFailure()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var attempts = 0;
            var logger = new CapturingLogger();
            await using var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    if (Interlocked.Increment(ref attempts) == 1)
                    {
                        return Task.FromResult(Result.Failure<bool>(ProvisioningErrors.MigrationStateUnknown()));
                    }

                    return Task.FromResult(Result.Success(true));
                },
                logger);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref attempts) == 1);

            Assert.False(heartbeat.IsLost);

            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await TestWaiter.WaitUntilAsync(() => Volatile.Read(ref attempts) == 2);
        }

        [Fact]
        public async Task DisposeAsync_StopsTheRenewalLoop()
        {
            var timeProvider = new ManualTimeProvider(FixedNow);
            var renewals = 0;
            var logger = new CapturingLogger();
            var heartbeat = Start(
                timeProvider,
                _ =>
                {
                    Interlocked.Increment(ref renewals);
                    return Task.FromResult(Result.Success(true));
                },
                logger);

            await heartbeat.DisposeAsync();
            timeProvider.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(50);

            Assert.Equal(0, Volatile.Read(ref renewals));
        }
    }
}
