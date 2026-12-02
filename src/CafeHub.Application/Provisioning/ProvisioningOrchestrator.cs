using System.Text;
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
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Provisioning
{
    public sealed class ProvisioningOrchestrator : IProvisioningJobRunner
    {
        private const string EnsureDatabaseStep = "EnsureDatabase";
        private const string InitializeSchemaStep = "InitializeSchema";
        private const string MarkReadyStep = "MarkReady";

        private static readonly IReadOnlyList<string> Steps = new[]
        {
            EnsureDatabaseStep,
            InitializeSchemaStep,
            MarkReadyStep,
        };

        private readonly IProvisioningJobStore jobStore;
        private readonly IProvisioningJobAttemptStore attemptStore;
        private readonly ITenantStore tenantStore;
        private readonly ITenantDatabaseStore tenantDatabaseStore;
        private readonly IOnboardingRequestStore onboardingRequestStore;
        private readonly ITenantDatabaseCreator databaseCreator;
        private readonly ITenantSchemaInitializer schemaInitializer;
        private readonly ITenantMigrationApplicator migrationApplicator;
        private readonly IMasterUnitOfWork unitOfWork;
        private readonly IPlatformAuditWriter auditWriter;
        private readonly INotificationDispatcher notificationDispatcher;
        private readonly ICurrentUser currentUser;
        private readonly TimeProvider timeProvider;
        private readonly ProvisioningRetryOptions retryOptions;
        private readonly ILogger<ProvisioningOrchestrator> logger;

        public ProvisioningOrchestrator(
            IProvisioningJobStore jobStore,
            IProvisioningJobAttemptStore attemptStore,
            ITenantStore tenantStore,
            ITenantDatabaseStore tenantDatabaseStore,
            IOnboardingRequestStore onboardingRequestStore,
            ITenantDatabaseCreator databaseCreator,
            ITenantSchemaInitializer schemaInitializer,
            ITenantMigrationApplicator migrationApplicator,
            IMasterUnitOfWork unitOfWork,
            IPlatformAuditWriter auditWriter,
            INotificationDispatcher notificationDispatcher,
            ICurrentUser currentUser,
            TimeProvider timeProvider,
            ProvisioningRetryOptions retryOptions,
            ILogger<ProvisioningOrchestrator> logger)
        {
            this.jobStore = jobStore;
            this.attemptStore = attemptStore;
            this.tenantStore = tenantStore;
            this.tenantDatabaseStore = tenantDatabaseStore;
            this.onboardingRequestStore = onboardingRequestStore;
            this.databaseCreator = databaseCreator;
            this.schemaInitializer = schemaInitializer;
            this.migrationApplicator = migrationApplicator;
            this.unitOfWork = unitOfWork;
            this.auditWriter = auditWriter;
            this.notificationDispatcher = notificationDispatcher;
            this.currentUser = currentUser;
            this.timeProvider = timeProvider;
            this.retryOptions = retryOptions;
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task RunAsync(ClaimedProvisioningJob claimedJob, CancellationToken cancellationToken, LeaseHeartbeat? lease = null)
        {
            ArgumentNullException.ThrowIfNull(claimedJob);

            var now = timeProvider.GetUtcNow();
            var job = await jobStore.FindByIdAsync(claimedJob.JobId, cancellationToken);

            if (job is null)
            {
                return;
            }

            var tenant = await tenantStore.FindByIdAsync(job.TenantId, cancellationToken);
            if (tenant is null)
            {
                return;
            }

            var request = await onboardingRequestStore.FindByIdAsync(
                tenant.OnboardingRequestId, cancellationToken);

            if (tenant.LifecycleStatus == TenantLifecycleStatus.Active)
            {
                if (IsLeaseLost(lease))
                {
                    return;
                }

                await LogSchemaBehindAsync(tenant, cancellationToken);
                await PersistMasterChangesAsync(
                    () => CompleteJobAsync(job, now, cancellationToken),
                    cancellationToken);
                return;
            }

            var attemptCount = (await attemptStore.FindByJobIdAsync(job.Id, cancellationToken)).Count;

            for (var index = 0; index < Steps.Count; index++)
            {
                if (IsLeaseLost(lease) || !leaseStillValid(job, now))
                {
                    return;
                }

                var step = Steps[index];
                var stepNow = timeProvider.GetUtcNow();
                var attempt = ProvisioningJobAttempt.Create(
                    Guid.CreateVersion7(),
                    job.Id,
                    attemptCount + 1,
                    ProvisioningJobAttemptStatus.Running,
                    stepNow,
                    null,
                    null,
                    stepNow);

                await attemptStore.AddAsync(attempt, cancellationToken);
                await PersistMasterChangesAsync(
                    () => Task.CompletedTask,
                    cancellationToken);

                var stepResult = await RunStepAsync(
                    index, tenant, request, attempt, job, stepNow, cancellationToken);

                if (IsLeaseLost(lease))
                {
                    return;
                }

                var finishedAt = timeProvider.GetUtcNow();
                if (stepResult.IsSuccess)
                {
                    attemptCount++;

                    if (index == Steps.Count - 1)
                    {
                        return;
                    }

                    await PersistMasterChangesAsync(
                        () =>
                        {
                            attempt.Complete(finishedAt);
                            return Task.CompletedTask;
                        },
                        cancellationToken);
                }
                else
                {
                    attemptCount++;

                    var nextAttempt = stepNow.AddSeconds(BackoffSeconds(attemptCount));
                    await PersistMasterChangesAsync(
                        async () =>
                        {
                            attempt.Fail(finishedAt, SanitizeError(stepResult.Error!.Message));
                            await FailOrRescheduleJobAsync(job, attemptCount, nextAttempt, cancellationToken);
                            await WriteFailureAuditAsync(job, stepResult.Error, cancellationToken);
                        },
                        cancellationToken);
                    return;
                }
            }
        }

        private async Task<Result> RunStepAsync(
            int index,
            Tenant tenant,
            OnboardingRequest? request,
            ProvisioningJobAttempt attempt,
            ProvisioningJob job,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            return index switch
            {
                0 => await EnsureDatabaseAsync(tenant, cancellationToken),
                1 => await InitializeSchemaAsync(tenant, request),
                _ => await MarkTenantReadyAsync(tenant, request, attempt, job, now, cancellationToken),
            };
        }

        private async Task<Result> EnsureDatabaseAsync(Tenant tenant, CancellationToken cancellationToken)
        {
            var result = await databaseCreator.EnsureDatabaseAsync(
                new TenantDatabaseSpec(tenant.Id, tenant.Slug),
                cancellationToken);
            if (result.IsFailure)
            {
                return Result.Failure(result.Error!);
            }

            var databaseInfo = result.Value!;
            var tenantDatabase = await tenantDatabaseStore.FindByTenantIdAsync(tenant.Id, cancellationToken);
            if (tenantDatabase is null)
            {
                tenantDatabase = TenantDatabase.Create(
                    Guid.CreateVersion7(),
                    tenant.Id,
                    databaseInfo.CredentialReference,
                    TenantDatabaseStatus.Provisioned,
                    timeProvider.GetUtcNow());
                await tenantDatabaseStore.AddAsync(tenantDatabase, cancellationToken);
            }
            else if (tenantDatabase.Status != TenantDatabaseStatus.Provisioned
                || !string.Equals(tenantDatabase.SecretReference, databaseInfo.CredentialReference, StringComparison.Ordinal))
            {
                tenantDatabase.MarkProvisioned(databaseInfo.CredentialReference, timeProvider.GetUtcNow());
                await tenantDatabaseStore.UpdateAsync(tenantDatabase, cancellationToken);
            }

            return Result.Success();
        }

        private async Task<Result> InitializeSchemaAsync(Tenant tenant, OnboardingRequest? request)
        {
            if (request is null)
            {
                return Result.Failure(ProvisioningErrors.InvalidTenantId());
            }

            return await schemaInitializer.InitializeAsync(
                new TenantInitializationRequest(
                    tenant.Id,
                    tenant.Slug,
                    request.OwnerEmail,
                    request.OwnerFullName,
                    request.OwnerPhoneNumber,
                    request.OwnerPasswordHash ?? string.Empty,
                    request.CafeName,
                    request.PlanVersionId.ToString()),
                CancellationToken.None);
        }

        private async Task CompleteJobAsync(ProvisioningJob job, DateTimeOffset now, CancellationToken cancellationToken)
        {
            job.Complete(now);
            await jobStore.UpdateAsync(job, cancellationToken);
        }

        private async Task PersistMasterChangesAsync(
            Func<Task> updateAsync,
            CancellationToken cancellationToken)
        {
            await unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                await updateAsync();
                await unitOfWork.CommitTransactionAsync(cancellationToken);
            }
            catch
            {
                await unitOfWork.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }

        private async Task LogSchemaBehindAsync(Tenant tenant, CancellationToken cancellationToken)
        {
            try
            {
                var tenantDatabase = await tenantDatabaseStore.FindByTenantIdAsync(
                    tenant.Id,
                    cancellationToken);
                if (tenantDatabase is null)
                {
                    return;
                }

                var planResult = await migrationApplicator.PlanAsync(
                    TenantDatabaseNaming.DatabaseName(tenant.Slug),
                    TenantMigrationStage.Provisioning,
                    cancellationToken);
                if (planResult.IsFailure || planResult.Value!.PendingMigrationIds.Count == 0)
                {
                    return;
                }

                logger.LogWarning(
                    "tenant.schema.behind {TenantId} {RecordedMigrationId} {LatestMigrationId}",
                    tenant.Id,
                    tenantDatabase.SchemaMigrationId,
                    planResult.Value.TargetMigrationId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "The schema state of the active tenant {TenantId} could not be read ({ExceptionType}).",
                    tenant.Id,
                    exception.GetType().Name);
            }
        }

        private async Task<Result> MarkTenantReadyAsync(
            Tenant tenant,
            OnboardingRequest? request,
            ProvisioningJobAttempt attempt,
            ProvisioningJob job,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var firstTransition = tenant.LifecycleStatus != TenantLifecycleStatus.Active;

            var recordResult = await RecordAppliedMigrationAsync(tenant, now, cancellationToken);
            if (recordResult.IsFailure)
            {
                return recordResult;
            }

            await PersistMasterChangesAsync(async () =>
            {
                var finishedAt = timeProvider.GetUtcNow();
                attempt.Complete(finishedAt);
                job.Complete(finishedAt);
                await jobStore.UpdateAsync(job, cancellationToken);
                tenant.TransitionTo(TenantLifecycleStatus.Active, now);
                await tenantStore.UpdateAsync(tenant, cancellationToken);

                auditWriter.Write(new PlatformAuditEntry
                {
                    ActorKind = PlatformAuditActorKind.System,
                    Action = "tenant.provisioned.succeeded",
                    TargetType = "tenant",
                    TargetId = tenant.Id,
                    Outcome = PlatformAuditOutcome.Succeeded,
                });
            }, cancellationToken);

            if (firstTransition)
            {
                await RequestReadinessNotificationAsync(tenant, request, cancellationToken);
            }

            return Result.Success();
        }

        private async Task<Result> RecordAppliedMigrationAsync(
            Tenant tenant,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var databaseName = TenantDatabaseNaming.DatabaseName(tenant.Slug);
            string? latestMigrationId;
            try
            {
                latestMigrationId = await migrationApplicator.GetLatestAppliedMigrationIdAsync(
                    databaseName,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "The applied migration of tenant {TenantId} could not be read ({ExceptionType}).",
                    tenant.Id,
                    exception.GetType().Name);
                return Result.Failure(ProvisioningErrors.MigrationStateUnknown());
            }

            if (string.IsNullOrWhiteSpace(latestMigrationId))
            {
                logger.LogWarning(
                    "The applied migration of tenant {TenantId} is unknown.",
                    tenant.Id);
                return Result.Failure(ProvisioningErrors.MigrationStateUnknown());
            }

            var planResult = await PlanProvisioningAsync(databaseName, tenant, cancellationToken);
            if (planResult.IsFailure)
            {
                logger.LogWarning(
                    "The schema of tenant {TenantId} could not be verified ({ErrorCode}).",
                    tenant.Id,
                    planResult.Error!.Code);
                return Result.Failure(
                    planResult.Error!.Code == ProvisioningErrors.MigrationStateUnknownCode
                        ? planResult.Error!
                        : ProvisioningErrors.SchemaNotReady());
            }

            if (planResult.Value!.PendingMigrationIds.Count > 0)
            {
                logger.LogWarning(
                    "The schema of tenant {TenantId} is behind the provisioning target.",
                    tenant.Id);
                return Result.Failure(ProvisioningErrors.SchemaNotReady());
            }

            var tenantDatabase = await tenantDatabaseStore.FindByTenantIdAsync(
                tenant.Id,
                cancellationToken);
            if (tenantDatabase is null)
            {
                return Result.Failure(ProvisioningErrors.MigrationStateUnknown());
            }

            tenantDatabase.RecordAppliedMigration(latestMigrationId, now);
            await tenantDatabaseStore.UpdateAsync(tenantDatabase, cancellationToken);

            return Result.Success();
        }

        private async Task<Result<TenantMigrationPlan>> PlanProvisioningAsync(
            string databaseName,
            Tenant tenant,
            CancellationToken cancellationToken)
        {
            try
            {
                return await migrationApplicator.PlanAsync(
                    databaseName,
                    TenantMigrationStage.Provisioning,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "The schema plan of tenant {TenantId} could not be read ({ExceptionType}).",
                    tenant.Id,
                    exception.GetType().Name);
                return Result.Failure<TenantMigrationPlan>(ProvisioningErrors.MigrationStateUnknown());
            }
        }

        private async Task RequestReadinessNotificationAsync(
            Tenant tenant,
            OnboardingRequest? request,
            CancellationToken cancellationToken)
        {
            if (request is null)
            {
                return;
            }

            var message = NotificationMessage.TenantReady(
                tenant.Id,
                request.OwnerEmail,
                request.CafeName,
                tenant.Slug);

            try
            {
                var result = await notificationDispatcher.DispatchAsync(
                    message,
                    NotificationDedupeKeys.TenantReady(tenant.Id),
                    cancellationToken);
                if (result.IsFailure)
                {
                    logger.LogWarning(
                        "The readiness notification for tenant {TenantId} failed with code {ErrorCode}.",
                        tenant.Id,
                        result.Error!.Code);
                }
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The readiness notification for tenant {TenantId} failed.", tenant.Id);
            }
        }

        private async Task FailOrRescheduleJobAsync(
            ProvisioningJob job,
            int attemptCount,
            DateTimeOffset nextAttempt,
            CancellationToken cancellationToken)
        {
            if (attemptCount >= retryOptions.MaxAttempts)
            {
                job.Fail(timeProvider.GetUtcNow());
                await jobStore.UpdateAsync(job, cancellationToken);
            }
            else
            {
                job.Reschedule(timeProvider.GetUtcNow(), nextAttempt);
                await jobStore.UpdateAsync(job, cancellationToken);
            }
        }

        private async Task WriteFailureAuditAsync(
            ProvisioningJob job,
            Error error,
            CancellationToken cancellationToken)
        {
            try
            {
                auditWriter.Write(new PlatformAuditEntry
                {
                    ActorKind = PlatformAuditActorKind.System,
                    Action = "tenant.provisioning.failed",
                    TargetType = "tenant",
                    TargetId = job.TenantId,
                    Outcome = PlatformAuditOutcome.Failed,
                    Reason = AuditReason(error.Code),
                });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "The failure audit for tenant {TenantId} could not be written ({ExceptionType}).",
                    job.TenantId,
                    exception.GetType().Name);
            }
        }

        private static string AuditReason(string errorCode)
        {
            if (string.IsNullOrWhiteSpace(errorCode)
                || errorCode.Any(character =>
                    !char.IsAsciiLetterOrDigit(character)
                    && character is not ('.' or '_' or '-')))
            {
                return "provisioning_failed";
            }

            var builder = new StringBuilder(errorCode.Length);
            foreach (var character in errorCode)
            {
                if (character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')
                {
                    builder.Append(character);
                }
                else if (character is >= 'A' and <= 'Z')
                {
                    builder.Append(char.ToLowerInvariant(character));
                }
                else
                {
                    builder.Append('_');
                }
            }

            var reason = builder.ToString().Trim('_');
            if (reason.Length == 0)
            {
                return "provisioning_failed";
            }

            if (reason[0] is < 'a' or > 'z')
            {
                reason = $"provisioning_{reason}";
            }

            return reason.Length <= 64 ? reason : reason[..64];
        }

        private static bool IsLeaseLost(LeaseHeartbeat? lease)
        {
            return lease is { IsLost: true };
        }

        private static bool leaseStillValid(ProvisioningJob job, DateTimeOffset now)
        {
            return job.LeaseExpiresAt is not null && job.LeaseExpiresAt > now;
        }

        private int BackoffSeconds(int attemptCount)
        {
            var seconds = retryOptions.BaseSeconds;
            for (var i = 1; i < attemptCount; i++)
            {
                seconds *= 2;
            }

            return Math.Min(seconds, retryOptions.MaxSeconds);
        }

        private static string SanitizeError(string? message)
        {
            return SanitizedFailure.Create(message).Value;
        }
    }
}
