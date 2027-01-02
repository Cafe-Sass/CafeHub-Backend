using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Media
{
    public sealed class MediaUploadCleanupService(
        IMediaUploadCleanupTenantStore tenantStore,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        MediaUploadPolicy policy,
        ILogger<MediaUploadCleanupService> logger)
        : IMediaUploadCleanupRunner
    {
        public async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            var tenantIds = await tenantStore.ListActiveTenantIdsAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();

            foreach (var tenantId in tenantIds)
            {
                try
                {
                    await CleanupTenantAsync(tenantId, now, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "media.upload.cleanup.failed {TenantId} {ExceptionType}",
                        tenantId,
                        exception.GetType().Name);
                }
            }
        }

        private async Task CleanupTenantAsync(
            Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            using var scope = scopeFactory.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<ITenantRegistryReader>();
            var registration = await registry.FindByIdAsync(tenantId, cancellationToken);
            if (registration is null || string.IsNullOrWhiteSpace(registration.SecretReference))
            {
                return;
            }

            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(TenantContext.Create(
                registration.TenantId,
                registration.SecretReference,
                true,
                registration.Slug));

            var store = scope.ServiceProvider.GetRequiredService<IMediaUploadStore>();
            var storage = scope.ServiceProvider.GetRequiredService<IMediaStorage>();
            var candidates = await store.ListCleanupCandidatesAsync(
                now, policy.CleanupBatchSize, cancellationToken);

            foreach (var upload in candidates)
            {
                if (MediaKey.TryParse(upload.TemporaryMediaKey, out var temporaryKey)
                    && temporaryKey is not null
                    && temporaryKey.Scope.TenantId == tenantId)
                {
                    await storage.DeleteAsync(temporaryKey, cancellationToken);
                }

                if (upload.ExpiresAt <= now)
                {
                    await store.RemoveAsync(upload, cancellationToken);
                }
            }
        }
    }
}
