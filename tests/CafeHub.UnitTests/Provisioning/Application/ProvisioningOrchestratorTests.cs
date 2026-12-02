using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Notifications;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Provisioning;
using CafeHub.Domain.Tenants;
using CafeHub.Domain.Tenants.Credentials;
using CafeHub.UnitTests.TestSupport;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Provisioning.Application
{
    public sealed class ProvisioningOrchestratorTests
    {
        private static readonly Guid JobId = Guid.CreateVersion7();
        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly Guid RequestId = Guid.CreateVersion7();
        private static readonly DateTimeOffset FixedNow = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

        private sealed class FakeJobStore : IProvisioningJobStore
        {
            private ProvisioningJob? _job;

            public ProvisioningJob? Job
            {
                get => _job;
                set
                {
                    _job = value;
                    PersistedStatus = value?.Status;
                }
            }

            public ProvisioningJobStatus? PersistedStatus { get; private set; }
            public int UpdateCallCount { get; private set; }
            public List<ProvisioningJob> UpdatedJobs { get; } = [];

            public Task AddAsync(ProvisioningJob job, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<ProvisioningJob?> FindByIdAsync(Guid jobId, CancellationToken cancellationToken)
            {
                return Task.FromResult(Job);
            }

            public Task<ProvisioningJob?> FindByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken)
            {
                return Task.FromResult<ProvisioningJob?>(null);
            }

            public Task UpdateAsync(ProvisioningJob job, CancellationToken cancellationToken)
            {
                UpdatedJobs.Add(job);
                UpdateCallCount++;
                return Task.CompletedTask;
            }

            public void CommitPending() => PersistedStatus = Job?.Status;
        }

        private sealed class FakeAttemptStore : IProvisioningJobAttemptStore
        {
            public List<ProvisioningJobAttempt> Attempts { get; } = [];
            public Dictionary<Guid, ProvisioningJobAttemptStatus> PersistedStatuses { get; } = [];

            public Task AddAsync(ProvisioningJobAttempt attempt, CancellationToken cancellationToken)
            {
                Attempts.Add(attempt);
                return Task.CompletedTask;
            }

            public Task<IReadOnlyList<ProvisioningJobAttempt>> FindByJobIdAsync(
                Guid jobId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult<IReadOnlyList<ProvisioningJobAttempt>>(Attempts);
            }

            public void CommitPending()
            {
                foreach (var attempt in Attempts)
                {
                    PersistedStatuses[attempt.Id] = attempt.Status;
                }
            }
        }

        private sealed class FakeTenantStore : ITenantStore
        {
            private Tenant? _tenant;
            private TenantLifecycleStatus? _pendingLifecycleStatus;

            public Tenant? Tenant
            {
                get => _tenant;
                set
                {
                    _tenant = value;
                    PersistedLifecycleStatus = value?.LifecycleStatus;
                    _pendingLifecycleStatus = null;
                }
            }

            public TenantLifecycleStatus? PersistedLifecycleStatus { get; private set; }
            public int FindByIdCallCount { get; private set; }
            public int UpdateCallCount { get; private set; }

            public Task<Tenant?> FindByOnboardingRequestIdAsync(
                Guid onboardingRequestId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult<Tenant?>(null);
            }

            public Task<Tenant?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken)
            {
                FindByIdCallCount++;
                return Task.FromResult(Tenant);
            }

            public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task UpdateAsync(Tenant tenant, CancellationToken cancellationToken)
            {
                _tenant = tenant;
                _pendingLifecycleStatus = tenant.LifecycleStatus;
                UpdateCallCount++;
                return Task.CompletedTask;
            }

            public void CommitPending()
            {
                if (_pendingLifecycleStatus is not null)
                {
                    PersistedLifecycleStatus = _pendingLifecycleStatus;
                    _pendingLifecycleStatus = null;
                }
            }

            public void RollbackPending() => _pendingLifecycleStatus = null;
        }

        private sealed class FakeTenantDatabaseStore : ITenantDatabaseStore
        {
            public TenantDatabase? Database { get; set; }
            public TenantDatabase? PendingDatabase { get; private set; }
            public bool RequireCommitForVisibility { get; set; }
            public int AddCallCount { get; private set; }
            public int UpdateCallCount { get; private set; }

            public Task<TenantDatabase?> FindByTenantIdAsync(
                Guid tenantId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(Database?.TenantId == tenantId ? Database : null);
            }

            public Task AddAsync(TenantDatabase tenantDatabase, CancellationToken cancellationToken)
            {
                if (RequireCommitForVisibility)
                {
                    PendingDatabase = tenantDatabase;
                }
                else
                {
                    Database = tenantDatabase;
                }

                AddCallCount++;
                return Task.CompletedTask;
            }

            public Task UpdateAsync(TenantDatabase tenantDatabase, CancellationToken cancellationToken)
            {
                if (RequireCommitForVisibility)
                {
                    PendingDatabase = tenantDatabase;
                }
                else
                {
                    Database = tenantDatabase;
                }

                UpdateCallCount++;
                return Task.CompletedTask;
            }

            public void CommitPending()
            {
                if (PendingDatabase is not null)
                {
                    Database = PendingDatabase;
                    PendingDatabase = null;
                }
            }

            public void RollbackPending() => PendingDatabase = null;
        }

        private sealed class FakeOnboardingRequestStore : IOnboardingRequestStore
        {
            public OnboardingRequest? Request { get; set; }

            public Task<OnboardingRequest?> FindPublicByEmailAsync(
                string emailLower,
                CancellationToken cancellationToken)
            {
                return Task.FromResult<OnboardingRequest?>(null);
            }

            public Task<OnboardingRequest?> FindByIdAsync(
                Guid id,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(Request);
            }

            public Task AddAsync(OnboardingRequest request, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task UpdateAsync(OnboardingRequest request, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<OnboardingRequestListPage> ListForReviewAsync(
                OnboardingRequestListRequest request,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(new OnboardingRequestListPage(new List<OnboardingRequest>(), 0));
            }
        }

        private sealed class FakeDatabaseCreator : ITenantDatabaseCreator
        {
            public int CreateCallCount { get; private set; }
            public Action? OnEnsureDatabase { get; set; }
            public Result<TenantDatabaseInfo> Result { get; set; } =
                global::CafeHub.Application.Abstractions.Results.Result.Success(
                    new TenantDatabaseInfo("db", "role_owner", "role_app", TenantDatabaseCredentialReference.CreateV1(TenantId)));

            public Task<Result<TenantDatabaseInfo>> EnsureDatabaseAsync(
                TenantDatabaseSpec spec,
                CancellationToken cancellationToken)
            {
                CreateCallCount++;
                OnEnsureDatabase?.Invoke();
                return Task.FromResult(Result);
            }
        }

        private sealed class FakeSchemaInitializer : ITenantSchemaInitializer
        {
            public int InitializeCallCount { get; private set; }
            public Result Result { get; set; } =
                global::CafeHub.Application.Abstractions.Results.Result.Success();
            public Func<Task>? OnInitialize { get; set; }

            public async Task<Result> InitializeAsync(
                TenantInitializationRequest request,
                CancellationToken cancellationToken)
            {
                InitializeCallCount++;

                if (OnInitialize is not null)
                {
                    await OnInitialize();
                }

                return Result;
            }
        }

        private sealed class FakeMigrationApplicator : ITenantMigrationApplicator
        {
            public string? LatestAppliedMigrationId { get; set; } =
                "20261104120000_AddTenantSchemaUpgradeTracking";
            public Exception? FailureToThrow { get; set; }
            public bool PlanHasPendingMigrations { get; set; }
            public string PlanTargetMigrationId { get; set; } = "20261128205555_AddPromoBanners";
            public Result<TenantMigrationPlan>? PlanResult { get; set; }
            public Exception? PlanFailureToThrow { get; set; }
            public TenantMigrationStage? PlannedStage { get; private set; }
            public List<string> ReadDatabases { get; } = [];
            public List<string> PlannedDatabases { get; } = [];
            public Action? OnReadLatestMigration { get; set; }

            public Task<Result> ApplyAsync(
                string databaseName,
                TenantMigrationStage stage,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(Result.Success());
            }

            public Task<Result> ApplyTargetAsync(
                string databaseName,
                string targetMigrationId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(Result.Success());
            }

            public Task<Result<TenantMigrationPlan>> PlanAsync(
                string databaseName,
                TenantMigrationStage stage,
                CancellationToken cancellationToken)
            {
                PlannedStage = stage;
                PlannedDatabases.Add(databaseName);

                if (PlanFailureToThrow is not null)
                {
                    throw PlanFailureToThrow;
                }

                if (PlanResult is not null)
                {
                    return Task.FromResult(PlanResult);
                }

                IReadOnlyList<string> pending = PlanHasPendingMigrations ? [PlanTargetMigrationId] : [];
                return Task.FromResult(Result.Success(
                    new TenantMigrationPlan(stage, PlanTargetMigrationId, pending)));
            }

            public Task<string?> GetLatestAppliedMigrationIdAsync(
                string databaseName,
                CancellationToken cancellationToken)
            {
                ReadDatabases.Add(databaseName);
                OnReadLatestMigration?.Invoke();

                if (FailureToThrow is not null)
                {
                    throw FailureToThrow;
                }

                return Task.FromResult(LatestAppliedMigrationId);
            }
        }

        private sealed class FakeUnitOfWork : IMasterUnitOfWork
        {
            public sealed record CommitSnapshot(
                TenantLifecycleStatus? TenantStatus,
                ProvisioningJobStatus? JobStatus,
                ProvisioningJobAttemptStatus? LatestAttemptStatus,
                string? SchemaMigrationId,
                int AuditEntryCount,
                int NotificationCount);

            public int BeginCount { get; private set; }
            public int CommitCount { get; private set; }
            public int RollbackCount { get; private set; }
            public List<CommitSnapshot> CommitSnapshots { get; } = [];
            public Action? OnCommit { get; set; }
            public Action? OnRollback { get; set; }
            public int? ThrowOnCommitNumber { get; set; }

            public Task BeginTransactionAsync(CancellationToken cancellationToken)
            {
                BeginCount++;
                return Task.CompletedTask;
            }

            public Task CommitTransactionAsync(CancellationToken cancellationToken)
            {
                CommitCount++;
                if (CommitCount == ThrowOnCommitNumber)
                {
                    throw new InvalidOperationException("Simulated commit failure.");
                }

                OnCommit?.Invoke();
                return Task.CompletedTask;
            }

            public Task RollbackTransactionAsync(CancellationToken cancellationToken)
            {
                RollbackCount++;
                OnRollback?.Invoke();
                return Task.CompletedTask;
            }
        }

        private sealed class FakeAuditWriter : IPlatformAuditWriter
        {
            public List<PlatformAuditEntry> Entries { get; } = [];
            public Exception? FailureToThrow { get; set; }

            public void Write(PlatformAuditEntry entry)
            {
                if (FailureToThrow is not null)
                {
                    throw FailureToThrow;
                }

                Entries.Add(entry);
            }
        }

        private sealed class FakeCurrentUser : ICurrentUser
        {
            public bool IsAuthenticated { get; set; } = true;
            public Guid? AdminId { get; set; } = Guid.CreateVersion7();
            public IReadOnlyCollection<string> Roles { get; set; } = new[] { "SuperAdmin" };
        }

        private sealed class CapturingLogger : ILogger<ProvisioningOrchestrator>
        {
            public List<(LogLevel Level, string Message)> Entries { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                return null;
            }

            public bool IsEnabled(LogLevel logLevel)
            {
                return true;
            }

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }

        internal sealed class FakeNotificationSender : INotificationDispatcher
        {
            public List<NotificationMessage> Messages { get; } = [];
            public Result? NextResult { get; set; }
            public Exception? NextException { get; set; }

            public Task<Result> DispatchAsync(
                NotificationMessage message, string dedupeKey, CancellationToken cancellationToken)
            {
                if (NextException is not null)
                {
                    throw NextException;
                }

                Messages.Add(message);
                return Task.FromResult(NextResult ?? Result.Success());
            }
        }

        private sealed class FixedTimeProvider : TimeProvider
        {
            private DateTimeOffset _now;
            public FixedTimeProvider(DateTimeOffset now) => _now = now;
            public override DateTimeOffset GetUtcNow() => _now;
            public void Advance(TimeSpan span) => _now = _now.Add(span);
        }

        private readonly FakeJobStore _jobStore = new();
        private readonly FakeAttemptStore _attemptStore = new();
        private readonly FakeTenantStore _tenantStore = new();
        private readonly FakeTenantDatabaseStore _databaseStore = new();
        private readonly FakeOnboardingRequestStore _requestStore = new();
        private readonly FakeDatabaseCreator _databaseCreator = new();
        private readonly FakeSchemaInitializer _schemaInitializer = new();
        private readonly FakeMigrationApplicator _migrationApplicator = new();
        private readonly FakeUnitOfWork _unitOfWork = new();
        private readonly FakeAuditWriter _auditWriter = new();
        private readonly FakeCurrentUser _currentUser = new();
        private readonly FakeNotificationSender _notificationSender = new();
        private readonly CapturingLogger _logger = new();
        private readonly FixedTimeProvider _timeProvider = new(FixedNow);
        private ProvisioningRetryOptions _retryOptions = new();

        private ProvisioningOrchestrator CreateOrchestrator()
        {
            _unitOfWork.OnCommit = () =>
            {
                _databaseStore.CommitPending();
                _tenantStore.CommitPending();
                _attemptStore.CommitPending();
                _jobStore.CommitPending();
                _unitOfWork.CommitSnapshots.Add(new FakeUnitOfWork.CommitSnapshot(
                    _tenantStore.PersistedLifecycleStatus,
                    _jobStore.PersistedStatus,
                    _attemptStore.Attempts.Count == 0
                        ? null
                        : _attemptStore.PersistedStatuses[_attemptStore.Attempts.Last().Id],
                    _databaseStore.Database?.SchemaMigrationId,
                    _auditWriter.Entries.Count,
                    _notificationSender.Messages.Count));
            };
            _unitOfWork.OnRollback = () =>
            {
                _databaseStore.RollbackPending();
                _tenantStore.RollbackPending();
            };

            return new(
                _jobStore,
                _attemptStore,
                _tenantStore,
                _databaseStore,
                _requestStore,
                _databaseCreator,
                _schemaInitializer,
                _migrationApplicator,
                _unitOfWork,
                _auditWriter,
                _notificationSender,
                _currentUser,
                _timeProvider,
                _retryOptions,
                _logger);
        }

        private static Tenant CreateTenant(TenantLifecycleStatus status = TenantLifecycleStatus.Provisioning)
        {
            return Tenant.Create(
                TenantId,
                RequestId,
                "my-cafe",
                status,
                FixedNow);
        }

        private static OnboardingRequest CreateRequest()
        {
            return OnboardingRequest.CreateForPublicRegistration(
                RequestId,
                Guid.CreateVersion7(),
                "owner@example.com",
                "Owner Name",
                null,
                "Cafe Name",
                "hash",
                "my-cafe",
                FixedNow);
        }

        private static ProvisioningJob CreateJobWithLease(
            TimeSpan? leaseDuration = null)
        {
            var job = ProvisioningJob.Create(JobId, TenantId, ProvisioningJobStatus.Pending, FixedNow);
            job.Claim("worker-1", FixedNow, leaseDuration ?? TimeSpan.FromSeconds(300));
            return job;
        }

        [Fact]
        public async Task RunAsync_PersistsTenantDatabaseBeforeMarkReadyQueriesIt()
        {
            _databaseStore.RequireCommitForVisibility = true;
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.LatestAppliedMigrationId = "20261128205555_AddPromoBanners";

            await CreateOrchestrator().RunAsync(
                new ClaimedProvisioningJob(JobId, TenantId),
                CancellationToken.None);

            Assert.NotNull(_databaseStore.Database);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(TenantId, _databaseStore.Database!.TenantId);
            Assert.Equal(TenantDatabaseCredentialReference.CreateV1(TenantId), _databaseStore.Database.SecretReference);
            Assert.Equal(TenantDatabaseStatus.Provisioned, _databaseStore.Database.Status);
            Assert.Equal("20261128205555_AddPromoBanners", _databaseStore.Database.SchemaMigrationId);
            Assert.Equal(3, _attemptStore.Attempts.Count);
            Assert.All(_attemptStore.Attempts, attempt =>
                Assert.Equal(ProvisioningJobAttemptStatus.Succeeded, attempt.Status));
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.PersistedStatus);
            Assert.Contains(_unitOfWork.CommitSnapshots, snapshot =>
                snapshot.TenantStatus == TenantLifecycleStatus.Active
                && snapshot.JobStatus == ProvisioningJobStatus.Succeeded
                && snapshot.LatestAttemptStatus == ProvisioningJobAttemptStatus.Succeeded
                && snapshot.SchemaMigrationId is not null
                && snapshot.AuditEntryCount == 1
                && snapshot.NotificationCount == 0);
            Assert.Single(_notificationSender.Messages);
        }

        [Fact]
        public async Task RunAsync_PersistsRunningAttemptBeforeEachExternalStage()
        {
            var stageStartStatuses = new List<ProvisioningJobAttemptStatus>();
            void AssertLatestAttemptWasPersistedRunning()
            {
                var attempt = _attemptStore.Attempts.Last();
                Assert.True(_attemptStore.PersistedStatuses.TryGetValue(attempt.Id, out var status));
                Assert.Equal(ProvisioningJobAttemptStatus.Running, status);
                stageStartStatuses.Add(status);
            }

            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _databaseCreator.OnEnsureDatabase = AssertLatestAttemptWasPersistedRunning;
            _schemaInitializer.OnInitialize = () =>
            {
                AssertLatestAttemptWasPersistedRunning();
                return Task.CompletedTask;
            };
            _migrationApplicator.OnReadLatestMigration = AssertLatestAttemptWasPersistedRunning;

            await CreateOrchestrator().RunAsync(
                new ClaimedProvisioningJob(JobId, TenantId),
                CancellationToken.None);

            Assert.Equal(3, stageStartStatuses.Count);
        }

        [Fact]
        public async Task RunAsync_PersistsFailureAttemptAndRescheduledJobTogether()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _schemaInitializer.Result = Result.Failure(ProvisioningErrors.MigrationFailed());

            await CreateOrchestrator().RunAsync(
                new ClaimedProvisioningJob(JobId, TenantId),
                CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.PersistedStatus);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed,
                _attemptStore.PersistedStatuses[_attemptStore.Attempts.Last().Id]);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Contains(_unitOfWork.CommitSnapshots, snapshot =>
                snapshot.TenantStatus == TenantLifecycleStatus.Provisioning
                && snapshot.JobStatus == ProvisioningJobStatus.Pending
                && snapshot.LatestAttemptStatus == ProvisioningJobAttemptStatus.Failed
                && snapshot.AuditEntryCount == 1);
        }

        [Fact]
        public async Task RunAsync_DoesNotPersistActiveWhenFinalMasterCommitFails()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _unitOfWork.ThrowOnCommitNumber = 6;

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateOrchestrator().RunAsync(
                new ClaimedProvisioningJob(JobId, TenantId),
                CancellationToken.None));

            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.PersistedLifecycleStatus);
            Assert.Empty(_notificationSender.Messages);
            Assert.Equal(1, _unitOfWork.RollbackCount);
            Assert.Equal(ProvisioningJobStatus.Running, _jobStore.PersistedStatus);
            Assert.Equal(ProvisioningJobAttemptStatus.Running,
                _attemptStore.PersistedStatuses[_attemptStore.Attempts.Last().Id]);
        }

        [Fact]
        public async Task HappyPath_RunsStepsInOrder_RecordsAttempts_MarksTenantReady()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.LatestAppliedMigrationId = "20261104120000_AddTenantSchemaUpgradeTracking";

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(3, _attemptStore.Attempts.Count);
            Assert.All(_attemptStore.Attempts, a => Assert.Equal(ProvisioningJobAttemptStatus.Succeeded, a.Status));
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(1, _tenantStore.UpdateCallCount);
            Assert.NotNull(_databaseStore.Database);
            Assert.Equal(TenantId, _databaseStore.Database!.TenantId);
            Assert.Equal(TenantDatabaseCredentialReference.CreateV1(TenantId), _databaseStore.Database.SecretReference);
            Assert.Equal(TenantDatabaseStatus.Provisioned, _databaseStore.Database.Status);
            Assert.Equal(1, _databaseStore.AddCallCount);
            Assert.Equal(1, _databaseStore.UpdateCallCount);
            Assert.Equal("20261104120000_AddTenantSchemaUpgradeTracking", _databaseStore.Database.SchemaMigrationId);
            Assert.Equal(6, _unitOfWork.CommitCount);
            Assert.Equal(6, _unitOfWork.BeginCount);
            Assert.Equal(0, _unitOfWork.RollbackCount);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.PersistedStatus);
            Assert.All(_attemptStore.PersistedStatuses.Values,
                status => Assert.Equal(ProvisioningJobAttemptStatus.Succeeded, status));
            Assert.Single(_auditWriter.Entries);
            Assert.Equal("tenant.provisioned.succeeded", _auditWriter.Entries[0].Action);
            Assert.Equal(1, _databaseCreator.CreateCallCount);
            Assert.Equal(1, _schemaInitializer.InitializeCallCount);
        }

        [Fact]
        public async Task RunAsync_WhenTheLeaseIsLostDuringSchema_DoesNotMarkTheTenantActiveOrWriteTheJob()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            var timeProvider = new ManualTimeProvider(FixedNow);
            await using var heartbeat = LeaseHeartbeat.Start(
                JobId,
                "worker-1",
                TimeSpan.FromSeconds(10),
                timeProvider,
                _ => Task.FromResult(Result.Success(false)),
                _logger);
            _schemaInitializer.OnInitialize = async () =>
            {
                timeProvider.Advance(TimeSpan.FromSeconds(10));
                await TestWaiter.WaitUntilAsync(() => heartbeat.IsLost);
            };

            await CreateOrchestrator().RunAsync(
                new ClaimedProvisioningJob(JobId, TenantId),
                CancellationToken.None,
                heartbeat);

            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Running, _jobStore.Job!.Status);
            Assert.Equal(0, _jobStore.UpdateCallCount);
            Assert.Equal(0, _tenantStore.UpdateCallCount);
            Assert.Equal(3, _unitOfWork.BeginCount);
            Assert.Equal(2, _attemptStore.Attempts.Count);
        }

        [Fact]
        public async Task HappyPath_WithLegacyProvisionedDatabaseMetadata_UpdatesToScopedReference()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            var existingDatabaseId = Guid.CreateVersion7();
            _databaseStore.Database = TenantDatabase.Create(
                existingDatabaseId,
                TenantId,
                TenantDatabaseCredentialReference.LegacyV1,
                TenantDatabaseStatus.Provisioned,
                FixedNow);

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(existingDatabaseId, _databaseStore.Database.Id);
            Assert.Equal(TenantDatabaseCredentialReference.CreateV1(TenantId), _databaseStore.Database.SecretReference);
            Assert.Equal(0, _databaseStore.AddCallCount);
            Assert.Equal(2, _databaseStore.UpdateCallCount);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(1, _tenantStore.UpdateCallCount);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
        }

        [Fact]
        public async Task HappyPath_UpdatesExistingIncompleteDatabaseMetadataOnRetry()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            var existingDatabaseId = Guid.CreateVersion7();
            _databaseStore.Database = TenantDatabase.Create(
                existingDatabaseId,
                TenantId,
                "old-reference",
                TenantDatabaseStatus.Failed,
                FixedNow);

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(existingDatabaseId, _databaseStore.Database.Id);
            Assert.Equal(TenantDatabaseCredentialReference.CreateV1(TenantId), _databaseStore.Database.SecretReference);
            Assert.Equal(TenantDatabaseStatus.Provisioned, _databaseStore.Database.Status);
            Assert.Equal(0, _databaseStore.AddCallCount);
            Assert.Equal(2, _databaseStore.UpdateCallCount);
            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
        }

        [Fact]
        public async Task FailingStep_StopsLaterSteps_RecordsSanitizedFailure_Reschedules()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _databaseCreator.Result = Result.Failure<TenantDatabaseInfo>(ProvisioningErrors.EnsureDatabaseFailed());

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Single(_attemptStore.Attempts);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts[0].Status);
            Assert.NotEqual(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Null(_databaseStore.Database);
            Assert.Equal(0, _tenantStore.UpdateCallCount);
            Assert.Equal(1, _databaseCreator.CreateCallCount);
            Assert.Equal(0, _schemaInitializer.InitializeCallCount);
        }

        [Fact]
        public async Task AlreadyActiveTenant_CompletesWithoutCallingCreatorOrInitializer()
        {
            _tenantStore.Tenant = CreateTenant(TenantLifecycleStatus.Active);
            _jobStore.Job = CreateJobWithLease();

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(0, _databaseCreator.CreateCallCount);
            Assert.Equal(0, _schemaInitializer.InitializeCallCount);
        }

        [Fact]
        public async Task ActiveTenantBehindTheLatestMigration_IsSkippedAndLogsTheGap()
        {
            _tenantStore.Tenant = CreateTenant(TenantLifecycleStatus.Active);
            _jobStore.Job = CreateJobWithLease();
            var database = TenantDatabase.Create(
                Guid.CreateVersion7(),
                TenantId,
                TenantDatabaseCredentialReference.CreateV1(TenantId),
                TenantDatabaseStatus.Provisioned,
                FixedNow);
            database.RecordAppliedMigration(
                "20261117233117_ExpandTask47ProductRemediation",
                FixedNow);
            _databaseStore.Database = database;
            _migrationApplicator.PlanHasPendingMigrations = true;

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(0, _databaseCreator.CreateCallCount);
            Assert.Equal(0, _schemaInitializer.InitializeCallCount);
            Assert.Equal(0, _databaseStore.UpdateCallCount);
            Assert.Contains(_logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("tenant.schema.behind", StringComparison.Ordinal)
                && entry.Message.Contains(TenantId.ToString(), StringComparison.Ordinal)
                && entry.Message.Contains("20261117233117_ExpandTask47ProductRemediation", StringComparison.Ordinal)
                && entry.Message.Contains("20261128205555_AddPromoBanners", StringComparison.Ordinal));
        }

        [Fact]
        public async Task ActiveTenantAtTheLatestMigration_LogsNoGap()
        {
            _tenantStore.Tenant = CreateTenant(TenantLifecycleStatus.Active);
            _jobStore.Job = CreateJobWithLease();
            var database = TenantDatabase.Create(
                Guid.CreateVersion7(),
                TenantId,
                TenantDatabaseCredentialReference.CreateV1(TenantId),
                TenantDatabaseStatus.Provisioned,
                FixedNow);
            database.RecordAppliedMigration("20261128205555_AddPromoBanners", FixedNow);
            _databaseStore.Database = database;

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.DoesNotContain(_logger.Entries, entry =>
                entry.Message.Contains("tenant.schema.behind", StringComparison.Ordinal));
        }

        [Fact]
        public async Task ActiveTenantWithoutDatabaseMetadata_IsSkippedWithoutReadingTheSchema()
        {
            _tenantStore.Tenant = CreateTenant(TenantLifecycleStatus.Active);
            _jobStore.Job = CreateJobWithLease();

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Null(_migrationApplicator.PlannedStage);
            Assert.DoesNotContain(_logger.Entries, entry =>
                entry.Message.Contains("tenant.schema.behind", StringComparison.Ordinal));
        }

        [Fact]
        public async Task ExhaustedAttempts_JobIsFailed_NothingReady_NoFurtherAttempts()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _databaseCreator.Result = Result.Failure<TenantDatabaseInfo>(ProvisioningErrors.EnsureDatabaseFailed());
            _retryOptions = new ProvisioningRetryOptions { MaxAttempts = 1, BaseSeconds = 30, MaxSeconds = 900 };

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Failed, _jobStore.Job!.Status);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Single(_attemptStore.Attempts);
        }

        [Fact]
        public async Task FailureReason_DoesNotContainSecrets()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _schemaInitializer.Result = Result.Failure(ProvisioningErrors.SeedingFailed());

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            var failedEntry = _auditWriter.Entries.LastOrDefault(e => e.Action == "tenant.provisioning.failed");
            Assert.NotNull(failedEntry);
            Assert.DoesNotContain("hash", failedEntry.Reason!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("password", failedEntry.Reason!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("connection", failedEntry.Reason!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ExpiredLease_AbortsWithoutMarkingReady()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease(TimeSpan.FromSeconds(1));
            _requestStore.Request = CreateRequest();
            _timeProvider.Advance(TimeSpan.FromSeconds(2));

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.NotEqual(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
        }

        [Fact]
        public async Task ProvisioningSuccess_RecordsTheLatestAppliedMigrationId()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.LatestAppliedMigrationId = "20261104120000_AddTenantSchemaUpgradeTracking";

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(
                "20261104120000_AddTenantSchemaUpgradeTracking",
                _databaseStore.Database!.SchemaMigrationId);
            Assert.Equal("cafehub_tenant_my_cafe", Assert.Single(_migrationApplicator.ReadDatabases));
            Assert.Equal(TenantMigrationStage.Provisioning, _migrationApplicator.PlannedStage);
        }

        [Fact]
        public async Task MigrationReadFailure_KeepsTheTenantNotActiveAndRetries()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.FailureToThrow = new InvalidOperationException(
                "Host=db;Password=secret;something failed");

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Null(_databaseStore.Database!.SchemaMigrationId);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts.Last().Status);
            Assert.Equal(6, _unitOfWork.BeginCount);
            AssertValidAuditReason("provisioning_migrationstateunknown");
            Assert.Contains(_logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains(TenantId.ToString(), StringComparison.Ordinal)
                && !entry.Message.Contains("Password=", StringComparison.Ordinal)
                && !entry.Message.Contains("Host=", StringComparison.Ordinal));
        }

        [Fact]
        public async Task UnknownLatestMigration_KeepsTheTenantNotActiveAndRetries()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.LatestAppliedMigrationId = null;

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Null(_databaseStore.Database!.SchemaMigrationId);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts.Last().Status);
            Assert.Equal(6, _unitOfWork.BeginCount);
            AssertValidAuditReason("provisioning_migrationstateunknown");
        }

        [Fact]
        public async Task SchemaPlanFailure_KeepsTheTenantNotActiveAndFailsWithSchemaNotReady()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.PlanResult = Result.Failure<TenantMigrationPlan>(
                Error.Failure("Upgrade.InconsistentHistory", "The tenant migration history is inconsistent."));

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Null(_databaseStore.Database!.SchemaMigrationId);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(6, _unitOfWork.BeginCount);
            AssertValidAuditReason("provisioning_schemanotready");
            Assert.Equal(TenantMigrationStage.Provisioning, _migrationApplicator.PlannedStage);
        }

        [Fact]
        public async Task SchemaBehindTheProvisioningTarget_KeepsTheTenantNotActiveAndFailsWithSchemaNotReady()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.PlanHasPendingMigrations = true;

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Null(_databaseStore.Database!.SchemaMigrationId);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(6, _unitOfWork.BeginCount);
            Assert.Equal(6, _unitOfWork.CommitCount);
            AssertValidAuditReason("provisioning_schemanotready");
            Assert.Equal("cafehub_tenant_my_cafe", Assert.Single(_migrationApplicator.PlannedDatabases));
        }

        [Fact]
        public async Task SchemaPlanReadFailure_KeepsTheTenantNotActiveAndFailsWithUnknownState()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.PlanFailureToThrow = new InvalidOperationException(
                "Host=db;Password=secret;plan failed");

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Null(_databaseStore.Database!.SchemaMigrationId);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(6, _unitOfWork.BeginCount);
            AssertValidAuditReason("provisioning_migrationstateunknown");
            Assert.DoesNotContain(_logger.Entries, entry =>
                entry.Message.Contains("Password=", StringComparison.Ordinal)
                || entry.Message.Contains("Host=", StringComparison.Ordinal));
        }

        [Fact]
        public async Task SchemaInitializerFailure_DoesNotReadTheMigrationStateOrActivateTheTenant()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _schemaInitializer.Result = Result.Failure(ProvisioningErrors.MigrationFailed());

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Empty(_migrationApplicator.ReadDatabases);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.PersistedLifecycleStatus);
            Assert.Equal(4, _unitOfWork.BeginCount);
            Assert.Equal(4, _unitOfWork.CommitCount);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts.Last().Status);
            AssertValidAuditReason("provisioning_migrationfailed");
        }

        [Fact]
        public async Task UnexpectedLatestMigrationFailure_AtMaxAttempts_FailsTheJobWithoutActivatingTheTenant()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.FailureToThrow = new InvalidOperationException("unexpected");
            _retryOptions = new ProvisioningRetryOptions { MaxAttempts = 1, BaseSeconds = 30, MaxSeconds = 900 };

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Failed, _jobStore.Job!.Status);
            Assert.Equal(3, _attemptStore.Attempts.Count);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts.Last().Status);
            Assert.Equal(ProvisioningJobStatus.Failed, _jobStore.PersistedStatus);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed,
                _attemptStore.PersistedStatuses[_attemptStore.Attempts.Last().Id]);
            AssertValidAuditReason("provisioning_migrationstateunknown");
        }

        [Fact]
        public async Task FailureAuditReason_ReplacesFreeTextErrorCodesWithTheGenericMachineCode()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _schemaInitializer.Result = Result.Failure(
                Error.Failure("Bad reason: Host=db;Password=secret!", "free text is not a reason code"));

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            var reason = FailedAuditReason();
            Assert.Matches("^[a-z][a-z0-9_]{0,63}$", reason);
            Assert.Equal("provisioning_failed", reason);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
        }

        [Fact]
        public async Task AuditWriterFailure_DoesNotMaskTheProvisioningFailure()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _migrationApplicator.FailureToThrow = new InvalidOperationException("read failed");
            _auditWriter.FailureToThrow = new InvalidOperationException("audit store unavailable");

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Pending, _jobStore.Job!.Status);
            Assert.Equal(ProvisioningJobAttemptStatus.Failed, _attemptStore.Attempts.Last().Status);
            Assert.Empty(_auditWriter.Entries);
            Assert.Contains(_logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains(TenantId.ToString(), StringComparison.Ordinal)
                && entry.Message.Contains("InvalidOperationException", StringComparison.Ordinal));
        }

        [Fact]
        public async Task AuditWriterFailure_AtMaxAttempts_StillFailsTheJob()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _databaseCreator.Result = Result.Failure<TenantDatabaseInfo>(ProvisioningErrors.EnsureDatabaseFailed());
            _auditWriter.FailureToThrow = new InvalidOperationException("audit store unavailable");
            _retryOptions = new ProvisioningRetryOptions { MaxAttempts = 1, BaseSeconds = 30, MaxSeconds = 900 };

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(ProvisioningJobStatus.Failed, _jobStore.Job!.Status);
            Assert.Equal(TenantLifecycleStatus.Provisioning, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Single(_attemptStore.Attempts);
            Assert.Empty(_auditWriter.Entries);
        }

        private string FailedAuditReason()
        {
            return _auditWriter.Entries.Last(entry => entry.Action == "tenant.provisioning.failed").Reason!;
        }

        private void AssertValidAuditReason(string expected)
        {
            var reason = FailedAuditReason();
            Assert.Matches("^[a-z][a-z0-9_]{0,63}$", reason);
            Assert.Equal(expected, reason);
        }

        [Fact]
        public async Task NullJob_ReturnsWithoutSideEffects()
        {
            _jobStore.Job = null;

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(0, _databaseCreator.CreateCallCount);
            Assert.Equal(0, _schemaInitializer.InitializeCallCount);
            Assert.Empty(_attemptStore.Attempts);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(21)]
        [InlineData(-1)]
        public void RetryOptions_RejectsMaxAttemptsOutsideRange(int maxAttempts)
        {
            var options = new ProvisioningRetryOptions { MaxAttempts = maxAttempts };

            var problems = options.Validate();

            Assert.Contains(problems, p => p.Contains("MaxAttempts", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3601)]
        [InlineData(-1)]
        public void RetryOptions_RejectsBaseSecondsOutsideRange(int baseSeconds)
        {
            var options = new ProvisioningRetryOptions { BaseSeconds = baseSeconds };

            var problems = options.Validate();

            Assert.Contains(problems, p => p.Contains("BaseSeconds", StringComparison.Ordinal));
        }

        [Fact]
        public void RetryOptions_RejectsMaxSecondsBelowBaseSeconds()
        {
            var options = new ProvisioningRetryOptions { BaseSeconds = 100, MaxSeconds = 50 };

            var problems = options.Validate();

            Assert.Contains(problems, p => p.Contains("MaxSeconds", StringComparison.Ordinal));
        }

        [Fact]
        public void RetryOptions_AcceptsDefaults()
        {
            var options = new ProvisioningRetryOptions();

            var problems = options.Validate();

            Assert.Empty(problems);
        }

        [Fact]
        public async Task FirstTransitionToReady_RequestsExactlyOneReadinessNotification()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            var message = Assert.Single(_notificationSender.Messages);
            Assert.Equal(NotificationKind.TenantReady, message.Kind);
            Assert.Equal(TenantId, message.TenantId);
            Assert.Equal("owner@example.com", message.RecipientEmail);
            Assert.Equal(NotificationTemplateKeys.TenantReady, message.TemplateKey);
        }

        [Fact]
        public async Task ReadinessMessage_ValuesContainOnlyCafeNameAndSlug()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            var message = Assert.Single(_notificationSender.Messages);
            Assert.Equal(new[] { "cafeName", "tenantSlug" }, message.Values.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal("Cafe Name", message.Values["cafeName"]);
            Assert.Equal("my-cafe", message.Values["tenantSlug"]);
        }

        [Fact]
        public async Task AlreadyActiveTenant_RepeatedFinalStep_RequestsNoNotification()
        {
            _tenantStore.Tenant = CreateTenant(TenantLifecycleStatus.Active);
            _jobStore.Job = CreateJobWithLease();

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Empty(_notificationSender.Messages);
        }

        [Fact]
        public async Task NotificationFailure_KeepsReadyStateAndJobOutcome()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _notificationSender.NextResult = Result.Failure(
                Error.Failure("Notifications.DeliveryFailed", "The notification could not be delivered."));

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
            Assert.Equal(ProvisioningJobAttemptStatus.Succeeded, _attemptStore.Attempts[0].Status);
        }

        [Fact]
        public async Task NotificationException_KeepsReadyStateAndJobOutcome()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _notificationSender.NextException = new InvalidOperationException("delivery failed");

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Equal(TenantLifecycleStatus.Active, _tenantStore.Tenant!.LifecycleStatus);
            Assert.Equal(ProvisioningJobStatus.Succeeded, _jobStore.Job!.Status);
        }

        [Fact]
        public async Task NotificationFailure_LogsSanitizedEntryWithoutRecipientOrValues()
        {
            _tenantStore.Tenant = CreateTenant();
            _jobStore.Job = CreateJobWithLease();
            _requestStore.Request = CreateRequest();
            _notificationSender.NextResult = Result.Failure(
                Error.Failure("Notifications.DeliveryFailed", "The notification could not be delivered."));

            var orchestrator = CreateOrchestrator();
            await orchestrator.RunAsync(new ClaimedProvisioningJob(JobId, TenantId), CancellationToken.None);

            Assert.Contains(_logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains(TenantId.ToString(), StringComparison.Ordinal)
                && entry.Message.Contains("Notifications.DeliveryFailed", StringComparison.Ordinal)
                && !entry.Message.Contains("owner@example.com", StringComparison.Ordinal)
                && !entry.Message.Contains("Cafe Name", StringComparison.Ordinal)
                && !entry.Message.Contains("my-cafe", StringComparison.Ordinal));
        }
    }
}
