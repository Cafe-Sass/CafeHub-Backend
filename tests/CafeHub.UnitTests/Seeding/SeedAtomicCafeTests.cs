using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Seeding;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedAtomicCafeTests
    {
        private const string ConnectionString = "Host=localhost;Database=cafehub";
        private const string ValidPassword = "Str0ng!DemoPassword";

        [Fact]
        public async Task EveryStepOfACafeRunsInOneSessionAndOneTransaction()
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var runner = CreateRunner(
                factory,
                new RecordingStep("first", store),
                new RecordingStep("second", store));

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedDemoData.Cafes.Count, factory.Opened.Count);
            Assert.Equal(SeedDemoData.Cafes.Select(cafe => cafe.Slug), factory.Commits);
            Assert.Equal(SeedDemoData.Cafes.Select(cafe => cafe.Slug), factory.Begins);
            Assert.Empty(factory.Rollbacks);
            Assert.Equal(
                new[] { "first", "second" },
                result.Value.Summary.Steps.Select(step => step.Name));

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var sessionSteps = factory.StepSessions
                    .Where(entry => entry.Slug == cafe.Slug)
                    .ToArray();

                Assert.Equal(2, sessionSteps.Length);
                Assert.All(
                    sessionSteps,
                    entry => Assert.Equal(factory.SessionIds[cafe.Slug], entry.Session));

                Assert.Equal(2, store.Entries(cafe.Slug).Count);
            }
        }

        [Fact]
        public async Task ProvisioningReadinessIsWaitedForBeforeOpeningEachCafeSession()
        {
            var events = new List<string>();
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store, events);
            var waiter = new SeedProvisioningWaiter(new RecordingTenantResolver(events, activeOnCall: 1));
            var runner = CreateRunner(factory, waiter, new RecordingStep("first", store));

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(
                new[]
                {
                    $"resolve:{SeedDemoData.NagmaSlug}:Active",
                    $"open:{SeedDemoData.NagmaSlug}",
                    $"step:{SeedDemoData.NagmaSlug}",
                    $"commit:{SeedDemoData.NagmaSlug}",
                    $"resolve:{SeedDemoData.QamarSlug}:Active",
                    $"open:{SeedDemoData.QamarSlug}",
                    $"step:{SeedDemoData.QamarSlug}",
                    $"commit:{SeedDemoData.QamarSlug}",
                },
                events);
        }

        [Fact]
        public async Task DelayedProvisioningCompletesBeforeTheTenantSessionOpens()
        {
            var events = new List<string>();
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store, events);
            var resolver = new RecordingTenantResolver(events, activeOnCall: 2);
            var waiter = new SeedProvisioningWaiter(resolver);
            var runner = CreateRunner(factory, waiter, new RecordingStep("first", store));

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(
                new[]
                {
                    $"resolve:{SeedDemoData.NagmaSlug}:Provisioning",
                    $"resolve:{SeedDemoData.NagmaSlug}:Active",
                    $"open:{SeedDemoData.NagmaSlug}",
                    $"step:{SeedDemoData.NagmaSlug}",
                    $"commit:{SeedDemoData.NagmaSlug}",
                    $"resolve:{SeedDemoData.QamarSlug}:Provisioning",
                    $"resolve:{SeedDemoData.QamarSlug}:Active",
                    $"open:{SeedDemoData.QamarSlug}",
                    $"step:{SeedDemoData.QamarSlug}",
                    $"commit:{SeedDemoData.QamarSlug}",
                },
                events);
        }

        [Fact]
        public async Task ProvisioningTimeoutDoesNotOpenASessionOrRunCafeSteps()
        {
            var events = new List<string>();
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store, events);
            var resolver = new RecordingTenantResolver(events, activeOnCall: int.MaxValue);
            var waiter = new SeedProvisioningWaiter(resolver);
            var step = new RecordingStep("first", store);
            var runner = CreateRunner(factory, waiter, 1, step);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("did not finish within 1 seconds", result.Error.Message, StringComparison.Ordinal);
            Assert.Empty(factory.Opened);
            Assert.Empty(factory.StepSessions);
        }

        [Fact]
        public async Task CancellationDuringProvisioningWaitDoesNotOpenASession()
        {
            var events = new List<string>();
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store, events);
            var resolver = new RecordingTenantResolver(events, activeOnCall: int.MaxValue);
            var waiter = new SeedProvisioningWaiter(resolver);
            var step = new RecordingStep("first", store);
            var runner = CreateRunner(factory, waiter, step);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                runner.RunAsync("Development", ConnectionString, cancellation.Token));

            Assert.Empty(factory.Opened);
            Assert.Empty(factory.StepSessions);
        }

        [Fact]
        public async Task AProvisioningWaitFailureOpensNoSessionAndRunsNoCafeSteps()
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var waiter = new FakeProvisioningWaiter(Result.Failure(
                SeedErrors.ProvisioningTimedOut(
                    SeedDemoData.NagmaSlug,
                    TimeSpan.FromSeconds(60))));
            var step = new RecordingStep("first", store);
            var runner = CreateRunner(factory, waiter, step);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains(SeedDemoData.NagmaSlug, result.Error.Message, StringComparison.Ordinal);
            Assert.Contains("did not finish within 60 seconds", result.Error.Message, StringComparison.Ordinal);
            Assert.Empty(factory.Opened);
            Assert.Empty(factory.StepSessions);
        }

        [Fact]
        public async Task AProvisioningFailureOpensNoSessionAndRunsNoCafeSteps()
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var waiter = new FakeProvisioningWaiter(Result.Failure(
                Error.Failure("Provisioning.DatabaseCreationFailed", "Database creation failed.")));
            var step = new RecordingStep("first", store);
            var runner = CreateRunner(factory, waiter, step);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("Database creation failed", result.Error.Message, StringComparison.Ordinal);
            Assert.Empty(factory.Opened);
            Assert.Empty(factory.StepSessions);
        }

        [Theory]
        [InlineData("first")]
        [InlineData("second")]
        public async Task AFailureInsideACafeRollsBackOnlyThatCafe(string failingStep)
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var first = new RecordingStep("first", store);
            var second = new RecordingStep("second", store);
            var failing = failingStep == "first" ? first : second;
            failing.ShouldFail = _ => true;
            var runner = CreateRunner(factory, first, second);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains(failingStep, result.Error.Message, StringComparison.Ordinal);
            Assert.Contains(SeedDemoData.NagmaSlug, result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(new[] { SeedDemoData.NagmaSlug }, factory.Rollbacks);
            Assert.Empty(factory.Commits);
            Assert.Empty(store.Entries(SeedDemoData.NagmaSlug));
            Assert.Empty(store.Entries(SeedDemoData.QamarSlug));
        }

        [Fact]
        public async Task AFailureInTheSecondCafeKeepsTheFirstCafeCommitted()
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var first = new RecordingStep("first", store)
            {
                ShouldFail = slug => slug == SeedDemoData.QamarSlug,
            };
            var runner = CreateRunner(factory, first, new RecordingStep("second", store));

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("first", result.Error.Message, StringComparison.Ordinal);
            Assert.Contains(SeedDemoData.QamarSlug, result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(new[] { SeedDemoData.NagmaSlug }, factory.Commits);
            Assert.Equal(new[] { SeedDemoData.QamarSlug }, factory.Rollbacks);
            Assert.Equal(2, store.Entries(SeedDemoData.NagmaSlug).Count);
            Assert.Empty(store.Entries(SeedDemoData.QamarSlug));
        }

        [Fact]
        public async Task ARerunAfterAFailureConvergesToTheUninterruptedState()
        {
            var expectedStore = new CafeStore();
            var expectedRunner = CreateRunner(
                new RecordingSessionFactory(expectedStore),
                new RecordingStep("first", expectedStore),
                new RecordingStep("second", expectedStore));
            var expected = await expectedRunner.RunAsync("Development", ConnectionString, CancellationToken.None);
            Assert.True(expected.IsSuccess, expected.Error?.Message);

            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store);
            var first = new RecordingStep("first", store)
            {
                ShouldFail = slug => slug == SeedDemoData.QamarSlug,
            };
            var second = new RecordingStep("second", store);
            var runner = CreateRunner(factory, first, second);

            var interrupted = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            Assert.True(interrupted.IsFailure);

            first.ShouldFail = _ => false;
            var rerun = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(rerun.IsSuccess, rerun.Error?.Message);
            Assert.Equal(expectedStore.Entries(SeedDemoData.NagmaSlug), store.Entries(SeedDemoData.NagmaSlug));
            Assert.Equal(expectedStore.Entries(SeedDemoData.QamarSlug), store.Entries(SeedDemoData.QamarSlug));
        }

        [Fact]
        public async Task ARunTwiceLeavesTheSameState()
        {
            var store = new CafeStore();
            var runner = CreateRunner(
                new RecordingSessionFactory(store),
                new RecordingStep("first", store),
                new RecordingStep("second", store));

            var first = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);
            Assert.True(first.IsSuccess, first.Error?.Message);
            var counts = SeedDemoData.Cafes
                .Select(cafe => (cafe.Slug, Count: store.Entries(cafe.Slug).Count))
                .ToArray();

            var second = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.Equal(
                counts,
                SeedDemoData.Cafes
                    .Select(cafe => (cafe.Slug, Count: store.Entries(cafe.Slug).Count))
                    .ToArray());
            Assert.All(second.Value.Summary.Steps, step => Assert.Equal(SeedStepStatus.Exists, step.Status));
        }

        [Fact]
        public async Task AGuardFailureOpensNoTransaction()
        {
            var store = new CafeStore();
            var factory = new RecordingSessionFactory(store)
            {
                OpenFailure = slug => SeedErrors.TenantSchemaBehind(slug),
            };
            var runner = CreateRunner(factory, new RecordingStep("first", store));

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.StepFailedCode, result.Error!.Code);
            Assert.Contains("first", result.Error.Message, StringComparison.Ordinal);
            Assert.Contains(SeedDemoData.NagmaSlug, result.Error.Message, StringComparison.Ordinal);
            Assert.Empty(factory.Begins);
            Assert.Empty(factory.Commits);
            Assert.Empty(factory.Rollbacks);
            Assert.Empty(store.Entries(SeedDemoData.NagmaSlug));
        }

        private static SeedRunner CreateRunner(
            ISeedCafeSessionFactory sessions,
            params ISeedCafeStep[] cafeSteps) =>
            CreateRunner(sessions, new FakeProvisioningWaiter(), 60, cafeSteps);

        private static SeedRunner CreateRunner(
            ISeedCafeSessionFactory sessions,
            ISeedProvisioningWaiter waiter,
            params ISeedCafeStep[] cafeSteps) =>
            CreateRunner(sessions, waiter, 60, cafeSteps);

        private static SeedRunner CreateRunner(
            ISeedCafeSessionFactory sessions,
            ISeedProvisioningWaiter waiter,
            int timeoutSeconds,
            params ISeedCafeStep[] cafeSteps)
        {
            return new SeedRunner(
                Array.Empty<ISeedStep>(),
                cafeSteps,
                sessions,
                waiter,
                new SeedOptions
                {
                    Enabled = true,
                    DemoPassword = ValidPassword,
                    AllowedDatabaseHosts = new[] { "localhost" },
                    ProvisioningTimeoutSeconds = timeoutSeconds,
                },
                new SeedClock(),
                new SeedSummaryStore(),
                new SeedRunState(),
                NullLogger<SeedRunner>.Instance);
        }

        private sealed class CafeStore
        {
            private readonly Dictionary<string, List<string>> entries = new(StringComparer.Ordinal);

            public IReadOnlyList<string> Entries(string slug) =>
                entries.TryGetValue(slug, out var list) ? list.ToArray() : Array.Empty<string>();

            public bool Contains(string slug, string entry) =>
                entries.TryGetValue(slug, out var list) && list.Contains(entry, StringComparer.Ordinal);

            public void Add(string slug, string entry)
            {
                if (!entries.TryGetValue(slug, out var list))
                {
                    list = [];
                    entries[slug] = list;
                }

                list.Add(entry);
            }

            public string[] Snapshot(string slug) => Entries(slug).ToArray();

            public void Restore(string slug, IReadOnlyList<string> snapshot)
            {
                entries[slug] = snapshot.ToList();
            }
        }

        private sealed class RecordingStep(string name, CafeStore store) : ISeedCafeStep
        {
            public string Name { get; } = name;

            public Func<string, bool> ShouldFail { get; set; } = _ => false;

            public Task<Result<SeedStepOutcome>> ExecuteAsync(
                ISeedCafeSession session,
                SeedCafeDefinition cafe,
                CancellationToken cancellationToken)
            {
                var entry = $"{Name}:{cafe.Slug}";
                if (session is RecordingSession recording)
                {
                    recording.Factory.RecordStep(Name, session);
                }

                if (ShouldFail(cafe.Slug))
                {
                    store.Add(cafe.Slug, entry);

                    return Task.FromResult(Result.Failure<SeedStepOutcome>(
                        Error.Failure("Demo.Steps.Broken", $"{Name} could not complete.")));
                }

                if (store.Contains(cafe.Slug, entry))
                {
                    return Task.FromResult(Result.Success(SeedStepOutcome.Exists()));
                }

                store.Add(cafe.Slug, entry);

                return Task.FromResult(Result.Success(SeedStepOutcome.Created()));
            }
        }

        private sealed class RecordingTenantResolver(List<string> events, int activeOnCall) : ITenantResolver
        {
            private readonly Dictionary<string, int> calls = new(StringComparer.Ordinal);

            public Task<Result<ResolvedTenant>> ResolveAsync(string rawSlug, CancellationToken cancellationToken)
            {
                calls.TryGetValue(rawSlug, out var callCount);
                callCount++;
                calls[rawSlug] = callCount;
                var state = callCount >= activeOnCall
                    ? TenantLifecycleStatus.Active
                    : TenantLifecycleStatus.Provisioning;
                events.Add($"resolve:{rawSlug}:{state}");

                return Task.FromResult(Result.Success(new ResolvedTenant(
                    Guid.NewGuid(),
                    rawSlug,
                    state,
                    state == TenantLifecycleStatus.Active ? "tenant-secret-reference" : null)));
            }
        }

        private sealed class RecordingSessionFactory(CafeStore store, List<string>? events = null) : ISeedCafeSessionFactory
        {
            public List<string> Opened { get; } = [];

            public List<string> Begins { get; } = [];

            public List<string> Commits { get; } = [];

            public List<string> Rollbacks { get; } = [];

            public Dictionary<string, Guid> SessionIds { get; } = new(StringComparer.Ordinal);

            public List<(string Step, string Slug, Guid Session)> StepSessions { get; } = [];

            public Func<string, Error>? OpenFailure { get; set; }

            public Task<Result<ISeedCafeSession>> OpenAsync(
                string slug,
                string ownerEmail,
                CancellationToken cancellationToken)
            {
                if (OpenFailure is not null)
                {
                    return Task.FromResult(Result.Failure<ISeedCafeSession>(OpenFailure(slug)));
                }

                var session = new RecordingSession(store, slug, this);
                Opened.Add(slug);
                events?.Add($"open:{slug}");
                SessionIds[slug] = session.TenantId;

                return Task.FromResult(Result.Success<ISeedCafeSession>(session));
            }

            public void RecordStep(string stepName, ISeedCafeSession session)
            {
                StepSessions.Add((stepName, session.Slug, session.TenantId));
                events?.Add($"step:{session.Slug}");
            }

            public void RecordCommit(string slug)
            {
                Commits.Add(slug);
                events?.Add($"commit:{slug}");
            }
        }

        private sealed class RecordingSession(
            CafeStore store,
            string slug,
            RecordingSessionFactory factory) : ISeedCafeSession
        {
            private string[] snapshot = [];

            public Guid TenantId { get; } = Guid.NewGuid();

            public string Slug { get; } = slug;

            public Guid OwnerUserId { get; } = Guid.NewGuid();

            public ISender Sender => null!;

            internal RecordingSessionFactory Factory { get; } = factory;

            public IDisposable BeginOwnerScope() => new SeedNoopScope();

            public Task BeginTransactionAsync(CancellationToken cancellationToken)
            {
                snapshot = store.Snapshot(Slug);
                Factory.Begins.Add(Slug);

                return Task.CompletedTask;
            }

            public Task CommitAsync(CancellationToken cancellationToken)
            {
                Factory.RecordCommit(Slug);

                return Task.CompletedTask;
            }

            public Task RollbackAsync(CancellationToken cancellationToken)
            {
                store.Restore(Slug, snapshot);
                Factory.Rollbacks.Add(Slug);

                return Task.CompletedTask;
            }

            public Task<Result<ISeedActingSession>> ActAsAsync(
                string email,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success<ISeedActingSession>(new ActingSession()));

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;

            private sealed class ActingSession : ISeedActingSession
            {
                public ISender Sender => null!;

                public IDisposable BeginActingScope() => new SeedNoopScope();
            }
        }
    }
}
