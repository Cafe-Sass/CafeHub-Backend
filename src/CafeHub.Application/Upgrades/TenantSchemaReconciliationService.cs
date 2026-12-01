using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Upgrades.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Upgrades
{
    public sealed class TenantSchemaReconciliationService : ITenantSchemaReconciliationRunner
    {
        private readonly IServiceScopeFactory scopeFactory;
        private readonly ITenantMigrationCatalog catalog;
        private readonly TenantSchemaReconciliationOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<TenantSchemaReconciliationService> logger;

        public TenantSchemaReconciliationService(
            IServiceScopeFactory scopeFactory,
            ITenantMigrationCatalog catalog,
            TenantSchemaReconciliationOptions options,
            TimeProvider timeProvider,
            ILogger<TenantSchemaReconciliationService> logger)
        {
            this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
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

            IReadOnlyList<TenantSchemaReconciliationCandidate> candidates;
            using (var scope = scopeFactory.CreateScope())
            {
                var store = scope.ServiceProvider.GetRequiredService<ITenantSchemaReconciliationStore>();
                candidates = await store.ListCandidatesAsync(
                    latestMigrationId,
                    timeProvider.GetUtcNow().Subtract(options.Interval),
                    options.MaxRunsPerTick,
                    cancellationToken);
            }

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
            using var scope = scopeFactory.CreateScope();
            var queue = scope.ServiceProvider.GetRequiredService<ITenantSchemaUpgradeQueue>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IMasterUnitOfWork>();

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
                await RollbackAsync(tenantId, unitOfWork);
                throw;
            }
        }

        private async Task RollbackAsync(Guid tenantId, IMasterUnitOfWork unitOfWork)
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
