using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades;
using CafeHub.Application.Upgrades.Contracts;
using CafeHub.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Upgrades.Application
{
    public sealed class TenantSchemaReconciliationServiceTests
    {
        private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        private const string Latest = "20261128205555_AddPromoBanners";

        private sealed class FakeTenant
        {
            public Guid TenantId { get; init; } = Guid.CreateVersion7();
            public TenantLifecycleStatus LifecycleStatus { get; set; } = TenantLifecycleStatus.Active;
            public TenantDatabaseStatus DatabaseStatus { get; set; } = TenantDatabaseStatus.Provisioned;
            public string? RecordedMigrationId { get; set; }
            public bool HasOpenRun { get; set; }
            public DateTimeOffset? FailedFinishedAt { get; set; }
        }

        private sealed class FakeStore : ITenantSchemaReconciliationStore
        {
            public List<FakeTenant> Tenants { get; } = [];
            public string? LatestSeen { get; private set; }
            public DateTimeOffset? FailedSinceSeen { get; private set; }
            public int? MaximumSeen { get; private set; }

            public Task<IReadOnlyList<TenantSchemaReconciliationCandidate>> ListCandidatesAsync(
                string latestMigrationId,
                DateTimeOffset failedSince,
                int maximumCandidates,
                CancellationToken cancellationToken)
            {
                LatestSeen = latestMigrationId;
                FailedSinceSeen = failedSince;
                MaximumSeen = maximumCandidates;

                IReadOnlyList<TenantSchemaReconciliationCandidate> candidates = Tenants
                    .Where(tenant =>
                        tenant.LifecycleStatus == TenantLifecycleStatus.Active &&
                        tenant.DatabaseStatus == TenantDatabaseStatus.Provisioned &&
                        !string.Equals(tenant.RecordedMigrationId, latestMigrationId, StringComparison.Ordinal) &&
                        !tenant.HasOpenRun &&
                        !(tenant.FailedFinishedAt is not null && tenant.FailedFinishedAt >= failedSince))
                    .OrderBy(tenant => tenant.TenantId)
                    .Take(maximumCandidates)
                    .Select(tenant => new TenantSchemaReconciliationCandidate(
                        tenant.TenantId,
                        tenant.RecordedMigrationId))
                    .ToArray();

                return Task.FromResult(candidates);
            }
        }

        private sealed class FakeQueue : ITenantSchemaUpgradeQueue
        {
            private readonly FakeStore _store;

            public FakeQueue(FakeStore store)
            {
                _store = store;
            }

            public List<(Guid TenantId, Guid? RequestedBy, TenantMigrationStage Stage)> Calls { get; } = [];
            public HashSet<Guid> TenantsToFail { get; } = [];
            public HashSet<Guid> TenantsToReject { get; } = [];

            public Task<Result<TenantSchemaUpgradeRun>> QueueAsync(
                Guid tenantId,
                Guid? requestedBy,
                TenantMigrationStage stage,
                CancellationToken cancellationToken)
            {
                Calls.Add((tenantId, requestedBy, stage));

                if (TenantsToFail.Contains(tenantId))
                {
                    throw new InvalidOperationException("queue failure");
                }

                if (TenantsToReject.Contains(tenantId))
                {
                    return Task.FromResult(Result.Failure<TenantSchemaUpgradeRun>(
                        TenantSchemaUpgradeErrors.ActiveRunExists()));
                }

                var tenant = _store.Tenants.Single(candidate => candidate.TenantId == tenantId);
                tenant.HasOpenRun = true;

                return Task.FromResult(Result.Success(TenantSchemaUpgradeRun.Create(
                    Guid.CreateVersion7(),
                    tenantId,
                    Latest,
                    requestedBy,
                    FixedNow)));
            }
        }

        private sealed class FakeCatalog : ITenantMigrationCatalog
        {
            public string? LatestMigrationId { get; set; } = Latest;

            public string? GetLatestMigrationId() => LatestMigrationId;
        }

        private sealed class FakeUnitOfWork : IMasterUnitOfWork
        {
            public int BeginCount { get; private set; }
            public int CommitCount { get; private set; }
            public int RollbackCount { get; private set; }

            public Task BeginTransactionAsync(CancellationToken cancellationToken)
            {
                BeginCount++;
                return Task.CompletedTask;
            }

            public Task CommitTransactionAsync(CancellationToken cancellationToken)
            {
                CommitCount++;
                return Task.CompletedTask;
            }

            public Task RollbackTransactionAsync(CancellationToken cancellationToken)
            {
                RollbackCount++;
                return Task.CompletedTask;
            }
        }

        private sealed class ScopeFactoryStub : IServiceScopeFactory
        {
            private readonly FakeStore _store;
            private readonly FakeQueue _queue;
            private readonly FakeUnitOfWork _unitOfWork;

            public ScopeFactoryStub(FakeStore store, FakeQueue queue, FakeUnitOfWork unitOfWork)
            {
                _store = store;
                _queue = queue;
                _unitOfWork = unitOfWork;
            }

            public int ScopeCount { get; private set; }

            public IServiceScope CreateScope()
            {
                ScopeCount++;
                return new ServiceScopeStub(new ServiceProviderStub(_store, _queue, _unitOfWork));
            }
        }

        private sealed class ServiceScopeStub : IServiceScope
        {
            public ServiceScopeStub(IServiceProvider serviceProvider)
            {
                ServiceProvider = serviceProvider;
            }

            public IServiceProvider ServiceProvider { get; }

            public void Dispose()
            {
            }
        }

        private sealed class ServiceProviderStub : IServiceProvider
        {
            private readonly FakeStore _store;
            private readonly FakeQueue _queue;
            private readonly FakeUnitOfWork _unitOfWork;

            public ServiceProviderStub(FakeStore store, FakeQueue queue, FakeUnitOfWork unitOfWork)
            {
                _store = store;
                _queue = queue;
                _unitOfWork = unitOfWork;
            }

            public object? GetService(Type serviceType)
            {
                if (serviceType == typeof(ITenantSchemaReconciliationStore))
                {
                    return _store;
                }

                if (serviceType == typeof(ITenantSchemaUpgradeQueue))
                {
                    return _queue;
                }

                if (serviceType == typeof(IMasterUnitOfWork))
                {
                    return _unitOfWork;
                }

                return null;
            }
        }

        private sealed class CapturingLogger : ILogger<TenantSchemaReconciliationService>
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

        private sealed class FixedTimeProvider : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => FixedNow;
        }

        private readonly FakeStore _store = new();
        private readonly FakeQueue _queue;
        private readonly FakeCatalog _catalog = new();
        private readonly FakeUnitOfWork _unitOfWork = new();
        private readonly CapturingLogger _logger = new();
        private readonly ScopeFactoryStub _scopeFactory;
        private readonly TenantSchemaReconciliationOptions _options = new()
        {
            Enabled = true,
            IntervalSeconds = 300,
            MaxRunsPerTick = 10,
        };

        public TenantSchemaReconciliationServiceTests()
        {
            _queue = new FakeQueue(_store);
            _scopeFactory = new ScopeFactoryStub(_store, _queue, _unitOfWork);
        }

        private TenantSchemaReconciliationService CreateService(TenantSchemaReconciliationOptions? options = null)
        {
            return new TenantSchemaReconciliationService(
                _scopeFactory,
                _catalog,
                options ?? _options,
                new FixedTimeProvider(),
                _logger);
        }

        [Fact]
        public async Task RunOnceAsync_EnqueuesExactlyOneLatestRunForAnOutdatedActiveTenant()
        {
            var tenant = new FakeTenant { RecordedMigrationId = "20261117233501_FinalizeTask47ProductTagIdentity" };
            _store.Tenants.Add(tenant);

            await CreateService().RunOnceAsync(CancellationToken.None);

            var call = Assert.Single(_queue.Calls);
            Assert.Equal(tenant.TenantId, call.TenantId);
            Assert.Null(call.RequestedBy);
            Assert.Equal(TenantMigrationStage.Latest, call.Stage);
            Assert.Equal(Latest, _store.LatestSeen);
            Assert.Equal(FixedNow.AddSeconds(-300), _store.FailedSinceSeen);
            Assert.Equal(10, _store.MaximumSeen);
            Assert.Equal(1, _unitOfWork.BeginCount);
            Assert.Equal(1, _unitOfWork.CommitCount);
            Assert.Equal(0, _unitOfWork.RollbackCount);
        }

        [Fact]
        public async Task RunOnceAsync_EnqueuesNothingWhenTheTenantIsUpToDate()
        {
            _store.Tenants.Add(new FakeTenant { RecordedMigrationId = Latest });

            await CreateService().RunOnceAsync(CancellationToken.None);

            Assert.Empty(_queue.Calls);
            Assert.Equal(0, _unitOfWork.BeginCount);
        }

        [Fact]
        public async Task RunOnceAsync_SkipsATenantWithAnOpenRunAndDoesNotDuplicateOnTheNextTick()
        {
            var tenant = new FakeTenant
            {
                RecordedMigrationId = "20261117233501_FinalizeTask47ProductTagIdentity",
                HasOpenRun = true,
            };
            _store.Tenants.Add(tenant);
            var service = CreateService();

            await service.RunOnceAsync(CancellationToken.None);
            Assert.Empty(_queue.Calls);

            tenant.HasOpenRun = false;
            await service.RunOnceAsync(CancellationToken.None);
            await service.RunOnceAsync(CancellationToken.None);

            Assert.Single(_queue.Calls);
        }

        [Fact]
        public async Task RunOnceAsync_SkipsTenantsThatAreNotActiveAndUsable()
        {
            var active = new FakeTenant { RecordedMigrationId = "old" };
            _store.Tenants.Add(active);
            _store.Tenants.Add(new FakeTenant
            {
                RecordedMigrationId = "old",
                LifecycleStatus = TenantLifecycleStatus.Suspended,
            });
            _store.Tenants.Add(new FakeTenant
            {
                RecordedMigrationId = "old",
                LifecycleStatus = TenantLifecycleStatus.Provisioning,
            });
            _store.Tenants.Add(new FakeTenant
            {
                RecordedMigrationId = "old",
                LifecycleStatus = TenantLifecycleStatus.Terminated,
            });
            _store.Tenants.Add(new FakeTenant
            {
                RecordedMigrationId = "old",
                DatabaseStatus = TenantDatabaseStatus.Failed,
            });

            await CreateService().RunOnceAsync(CancellationToken.None);

            var call = Assert.Single(_queue.Calls);
            Assert.Equal(active.TenantId, call.TenantId);
        }

        [Fact]
        public async Task RunOnceAsync_EnqueuesAtMostTheCapAndContinuesOnTheNextTick()
        {
            for (var index = 0; index < 3; index++)
            {
                _store.Tenants.Add(new FakeTenant { RecordedMigrationId = "old" });
            }

            var service = CreateService(new TenantSchemaReconciliationOptions
            {
                Enabled = true,
                IntervalSeconds = 300,
                MaxRunsPerTick = 2,
            });

            await service.RunOnceAsync(CancellationToken.None);
            Assert.Equal(2, _queue.Calls.Count);

            await service.RunOnceAsync(CancellationToken.None);
            Assert.Equal(3, _queue.Calls.Count);
        }

        [Fact]
        public async Task RunOnceAsync_ContinuesAfterOneTenantFails()
        {
            var failing = new FakeTenant { RecordedMigrationId = "old" };
            var healthy = new FakeTenant { RecordedMigrationId = "old" };
            _store.Tenants.Add(failing);
            _store.Tenants.Add(healthy);
            _queue.TenantsToFail.Add(failing.TenantId);

            await CreateService().RunOnceAsync(CancellationToken.None);

            Assert.Equal(2, _queue.Calls.Count);
            Assert.Equal(1, _unitOfWork.CommitCount);
            Assert.Equal(1, _unitOfWork.RollbackCount);
            Assert.Equal(3, _scopeFactory.ScopeCount);
            Assert.Contains(_logger.Messages, message =>
                message.Contains(failing.TenantId.ToString(), StringComparison.Ordinal) &&
                message.Contains("InvalidOperationException", StringComparison.Ordinal));
            Assert.DoesNotContain(_logger.Messages, message =>
                message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("connection", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("secret", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task RunOnceAsync_DoesNotEnqueueAgainWhenTheQueueRejectsTheTenant()
        {
            var rejected = new FakeTenant { RecordedMigrationId = "old" };
            _store.Tenants.Add(rejected);
            _queue.TenantsToReject.Add(rejected.TenantId);

            await CreateService().RunOnceAsync(CancellationToken.None);

            Assert.Single(_queue.Calls);
            Assert.Equal(0, _unitOfWork.CommitCount);
            Assert.Equal(1, _unitOfWork.RollbackCount);
            Assert.Contains(_logger.Messages, message =>
                message.Contains(TenantSchemaUpgradeErrors.ActiveRunExistsCode, StringComparison.Ordinal));
        }

        [Fact]
        public async Task RunOnceAsync_DoesNotReenqueueATenantWhoseRunFailedWithinTheInterval()
        {
            var tenant = new FakeTenant
            {
                RecordedMigrationId = "old",
                FailedFinishedAt = FixedNow.AddSeconds(-60),
            };
            _store.Tenants.Add(tenant);
            var service = CreateService();

            await service.RunOnceAsync(CancellationToken.None);
            Assert.Empty(_queue.Calls);

            tenant.FailedFinishedAt = FixedNow.AddSeconds(-600);
            await service.RunOnceAsync(CancellationToken.None);
            Assert.Single(_queue.Calls);
        }

        [Fact]
        public async Task RunOnceAsync_DoesNothingWhenNoLatestMigrationIsKnown()
        {
            _catalog.LatestMigrationId = null;
            _store.Tenants.Add(new FakeTenant { RecordedMigrationId = "old" });

            await CreateService().RunOnceAsync(CancellationToken.None);

            Assert.Empty(_queue.Calls);
            Assert.Null(_store.MaximumSeen);
            Assert.Contains(_logger.Messages, message =>
                message.Contains("unavailable", StringComparison.Ordinal));
        }
    }
}
