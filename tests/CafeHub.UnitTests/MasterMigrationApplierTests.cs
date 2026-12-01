using CafeHub.Application.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests
{
    public sealed class MasterMigrationApplierTests
    {
        [Fact]
        public void OptionsBinder_WhenMissing_UsesDisabledDefault()
        {
            var options = MasterMigrationOptionsBinder.Bind(configuration: null);

            Assert.False(options.ApplyOnStartup);
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("false", false)]
        public void OptionsBinder_BindsBoolean(string value, bool expected)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MasterMigrationConfigurationKeys.ApplyOnStartupPath] = value,
                })
                .Build();

            var options = MasterMigrationOptionsBinder.Bind(configuration);

            Assert.Equal(expected, options.ApplyOnStartup);
        }

        [Theory]
        [InlineData("yes")]
        [InlineData("1")]
        public void OptionsBinder_RejectsInvalidBoolean(string value)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MasterMigrationConfigurationKeys.ApplyOnStartupPath] = value,
                })
                .Build();

            var exception = Assert.Throws<InvalidMasterMigrationConfigurationException>(
                () => MasterMigrationOptionsBinder.Bind(configuration));

            Assert.Contains(MasterMigrationConfigurationKeys.ApplyOnStartupPath, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ApplyAsync_AppliesPendingMigrationsInOrder_AndLogsTheResult()
        {
            var backend = new FakeMasterMigrationBackend(
                ["001_initial", "002_plans", "003_notifications"],
                ["001_initial"]);
            var logger = new FakeLogger<MasterMigrationApplier>();
            var applier = new MasterMigrationApplier(backend, logger);

            var result = await applier.ApplyAsync(CancellationToken.None);

            Assert.Equal(["002_plans", "003_notifications"], backend.AppliedMigrationIds);
            Assert.Equal(2, result.PendingCount);
            Assert.Equal(2, result.AppliedCount);
            Assert.Equal("003_notifications", result.FinalMigrationId);
            Assert.Contains(logger.Entries, entry => entry.Message.Contains("2", StringComparison.Ordinal));
            Assert.Contains(logger.Entries, entry => entry.Message.Contains("003_notifications", StringComparison.Ordinal));
        }

        [Fact]
        public async Task ApplyAsync_WithNoPendingMigrations_IsNoOpAndLogsZero()
        {
            var backend = new FakeMasterMigrationBackend(["001_initial"], ["001_initial"]);
            var logger = new FakeLogger<MasterMigrationApplier>();
            var applier = new MasterMigrationApplier(backend, logger);

            var result = await applier.ApplyAsync(CancellationToken.None);

            Assert.Empty(backend.AppliedMigrationIds);
            Assert.Equal(0, result.PendingCount);
            Assert.Equal(0, result.AppliedCount);
            Assert.Equal("001_initial", result.FinalMigrationId);
            Assert.Contains(logger.Entries, entry => entry.Message.Contains("0", StringComparison.Ordinal));
        }

        [Theory]
        [MemberData(nameof(InvalidHistories))]
        public async Task ApplyAsync_WithUnknownOrOutOfOrderHistory_FailsWithoutApplying(
            string[] known,
            string[] applied)
        {
            var backend = new FakeMasterMigrationBackend(known, applied);
            var applier = new MasterMigrationApplier(backend, new FakeLogger<MasterMigrationApplier>());

            var exception = await Assert.ThrowsAsync<MasterMigrationHistoryException>(
                () => applier.ApplyAsync(CancellationToken.None));

            Assert.Equal(MasterMigrationErrorCodes.HistoryInvalid, exception.ErrorCode);
            Assert.Empty(backend.AppliedMigrationIds);
        }

        public static IEnumerable<object[]> InvalidHistories()
        {
            yield return [new[] { "001_initial", "002_plans" }, new[] { "001_initial", "999_unknown" }];
            yield return [new[] { "001_initial", "002_plans", "003_notifications" }, new[] { "001_initial", "003_notifications" }];
            yield return [new[] { "001_initial", "002_plans" }, new[] { "002_plans", "001_initial" }];
        }

        [Fact]
        public async Task ApplyAsync_ConcurrentInstancesShareTheLock_AndSecondReadsHistoryAfterLock()
        {
            var backend = new FakeMasterMigrationBackend(["001_initial", "002_plans"]);
            backend.PauseFirstMigration = true;
            var first = new MasterMigrationApplier(backend, new FakeLogger<MasterMigrationApplier>());
            var second = new MasterMigrationApplier(backend, new FakeLogger<MasterMigrationApplier>());

            var firstRun = first.ApplyAsync(CancellationToken.None);
            await backend.FirstMigrationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var secondRun = second.ApplyAsync(CancellationToken.None);
            await backend.SecondLockRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
            backend.ReleaseFirstMigration.TrySetResult();

            var results = await Task.WhenAll(firstRun, secondRun);

            Assert.Equal(["001_initial", "002_plans"], backend.AppliedMigrationIds);
            Assert.Equal(2, results.Sum(result => result.AppliedCount));
            Assert.Contains(results, result => result.PendingCount == 0);
            Assert.Equal(2, backend.AppliedHistoryReadCount);
            Assert.Equal(2, backend.HistoryReadsWhileLockHeld);
        }

        [Fact]
        public async Task ApplyAsync_FailureLoggingNeverContainsConnectionString()
        {
            const string connectionString = "Host=secret.example;Password=very-secret";
            var backend = new FakeMasterMigrationBackend(["001_initial"])
            {
                FailureMessage = connectionString,
            };
            var logger = new FakeLogger<MasterMigrationApplier>();
            var applier = new MasterMigrationApplier(backend, logger);

            await Assert.ThrowsAsync<MasterMigrationApplyException>(
                () => applier.ApplyAsync(CancellationToken.None));

            Assert.DoesNotContain(logger.Entries, entry => entry.Message.Contains(connectionString, StringComparison.Ordinal));
        }

        private sealed class FakeMasterMigrationBackend : IMasterMigrationBackend
        {
            private readonly SemaphoreSlim migrationLock = new(1, 1);
            private readonly IReadOnlyList<string> knownMigrationIds;
            private readonly List<string> appliedMigrationIds;
            private int lockRequestCount;

            public FakeMasterMigrationBackend(
                IReadOnlyList<string> knownMigrationIds,
                IReadOnlyList<string>? appliedMigrationIds = null)
            {
                this.knownMigrationIds = knownMigrationIds;
                this.appliedMigrationIds = appliedMigrationIds?.ToList() ?? [];
            }

            public List<string> AppliedMigrationIds { get; } = [];

            public TaskCompletionSource FirstMigrationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public TaskCompletionSource SecondLockRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public TaskCompletionSource ReleaseFirstMigration { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public bool PauseFirstMigration { get; set; }

            public string? FailureMessage { get; set; }

            public int AppliedHistoryReadCount { get; private set; }

            public int HistoryReadsWhileLockHeld { get; private set; }

            public async Task<IAsyncDisposable> AcquireLockAsync(CancellationToken cancellationToken)
            {
                var request = Interlocked.Increment(ref lockRequestCount);
                if (request == 2)
                {
                    SecondLockRequested.TrySetResult();
                }

                await migrationLock.WaitAsync(cancellationToken);
                return new AsyncLock(migrationLock);
            }

            public IReadOnlyList<string> GetKnownMigrationIds() => knownMigrationIds;

            public Task<IReadOnlyList<string>> GetAppliedMigrationIdsAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AppliedHistoryReadCount++;
                if (migrationLock.CurrentCount == 0)
                {
                    HistoryReadsWhileLockHeld++;
                }

                return Task.FromResult<IReadOnlyList<string>>(appliedMigrationIds.ToArray());
            }

            public async Task ApplyMigrationAsync(string migrationId, CancellationToken cancellationToken)
            {
                if (FailureMessage is not null)
                {
                    throw new InvalidOperationException(FailureMessage);
                }

                if (PauseFirstMigration && AppliedMigrationIds.Count == 0)
                {
                    FirstMigrationStarted.TrySetResult();
                    await ReleaseFirstMigration.Task.WaitAsync(cancellationToken);
                }

                AppliedMigrationIds.Add(migrationId);
                appliedMigrationIds.Add(migrationId);
            }

            private sealed class AsyncLock(SemaphoreSlim migrationLock) : IAsyncDisposable
            {
                public ValueTask DisposeAsync()
                {
                    migrationLock.Release();
                    return ValueTask.CompletedTask;
                }
            }
        }
    }
}
