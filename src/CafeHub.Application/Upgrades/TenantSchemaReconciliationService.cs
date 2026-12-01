using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades.Contracts;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Upgrades
{
    public sealed class TenantSchemaReconciliationService : ITenantSchemaReconciliationRunner
    {
        private readonly ITenantSchemaReconciliationStore store;
        private readonly ITenantSchemaUpgradeQueue queue;
        private readonly ITenantMigrationCatalog catalog;
        private readonly IMasterUnitOfWork unitOfWork;
        private readonly TenantSchemaReconciliationOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<TenantSchemaReconciliationService> logger;

        public TenantSchemaReconciliationService(
            ITenantSchemaReconciliationStore store,
            ITenantSchemaUpgradeQueue queue,
            ITenantMigrationCatalog catalog,
            IMasterUnitOfWork unitOfWork,
            TenantSchemaReconciliationOptions options,
            TimeProvider timeProvider,
            ILogger<TenantSchemaReconciliationService> logger)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.queue = queue ?? throw new ArgumentNullException(nameof(queue));
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            var latestMigrationId = catalog.GetLatestMigrationId();
            if (string.IsNullOrWhiteSpace(latestMigrationId))
            {
                logger.LogWarning("tenant.schema.reconciliation.unavailable");
                return;
            }

            var failedSince = timeProvider.GetUtcNow().Subtract(options.Interval);
            var candidates = await store.ListCandidatesAsync(
                latestMigrationId,
                failedSince,
                options.MaxRunsPerTick,
                cancellationToken);

            var enqueued = 0;
            foreach (var candidate in candidates)
            {
                try
                {
                    if (await QueueAsync(candidate.TenantId, cancellationToken))
                    {
                        enqueued++;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "tenant.schema.reconciliation.failed {TenantId} {ExceptionType}",
                        candidate.TenantId,
                        exception.GetType().Name);
                }
            }

            logger.LogInformation(
                "tenant.schema.reconciliation.completed {CandidateCount} {EnqueuedCount}",
                candidates.Count,
                enqueued);
        }

        private async Task<bool> QueueAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            await unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await queue.QueueAsync(
                    tenantId,
                    null,
                    TenantMigrationStage.Latest,
                    cancellationToken);

                if (result.IsFailure)
                {
                    await unitOfWork.RollbackTransactionAsync(cancellationToken);
                    logger.LogInformation(
                        "tenant.schema.reconciliation.skipped {TenantId} {ErrorCode}",
                        tenantId,
                        result.Error!.Code);
                    return false;
                }

                await unitOfWork.CommitTransactionAsync(cancellationToken);
                logger.LogInformation(
                    "tenant.schema.reconciliation.enqueued {TenantId} {RunId}",
                    tenantId,
                    result.Value!.Id);
                return true;
            }
            catch
            {
                await RollbackAsync(tenantId);
                throw;
            }
        }

        private async Task RollbackAsync(Guid tenantId)
        {
            try
            {
                await unitOfWork.RollbackTransactionAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "tenant.schema.reconciliation.rollback.failed {TenantId} {ExceptionType}",
                    tenantId,
                    exception.GetType().Name);
            }
        }
    }
}
