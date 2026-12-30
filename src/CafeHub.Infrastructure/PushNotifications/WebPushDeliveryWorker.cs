using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.PushNotifications
{
    internal sealed class WebPushDeliveryWorker : BackgroundService
    {
        internal static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

        private readonly IOrderPushDispatcher dispatcher;
        private readonly IServiceScopeFactory scopeFactory;
        private readonly WebPushOptions options;
        private readonly ILogger<WebPushDeliveryWorker> logger;

        public WebPushDeliveryWorker(
            IOrderPushDispatcher dispatcher,
            IServiceScopeFactory scopeFactory,
            WebPushOptions options,
            ILogger<WebPushDeliveryWorker> logger)
        {
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var delivery in dispatcher.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await DeliverAsync(delivery, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    logger.LogWarning("Web push delivery failed for order {OrderId}.", delivery.OrderId);
                }
            }
        }

        private async Task DeliverAsync(OrderPushDelivery delivery, CancellationToken stoppingToken)
        {
            if (!options.IsEnabled)
            {
                return;
            }

            using var scope = scopeFactory.CreateScope();
            var services = scope.ServiceProvider;
            var tenant = await services.GetRequiredService<ITenantRegistryReader>()
                .FindByIdAsync(delivery.TenantId, stoppingToken);
            if (tenant is null)
            {
                logger.LogWarning("Web push delivery was skipped for order {OrderId}: the tenant is missing.", delivery.OrderId);
                return;
            }

            var resolved = new ResolvedTenant(
                tenant.TenantId,
                tenant.Slug,
                tenant.State,
                tenant.SecretReference);
            if (services.GetRequiredService<ITenantStateGuard>().EnsureUsable(resolved).IsFailure)
            {
                logger.LogWarning("Web push delivery was skipped for order {OrderId}: the tenant is unavailable.", delivery.OrderId);
                return;
            }

            services.GetRequiredService<ITenantContextSetter>()
                .Set(TenantContext.Create(resolved.TenantId, resolved.SecretReference!, true, resolved.Slug));

            var store = services.GetRequiredService<IPushSubscriptionStore>();
            var sender = services.GetRequiredService<IWebPushSender>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var subscriptions = await store.ListDeliverableAsync(
                delivery.BranchId,
                delivery.StationIds,
                delivery.HasUnroutedItems,
                now,
                stoppingToken);
            var payload = PushNotificationPayload
                .OrderSubmitted(delivery.OrderId, delivery.BranchId)
                .Serialize();

            foreach (var subscription in subscriptions)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(SendTimeout);
                try
                {
                    var status = await sender.SendAsync(subscription, payload, timeout.Token);
                    if (status == WebPushSendStatus.Gone)
                    {
                        await store.DeleteAsync(subscription.Id, stoppingToken);
                    }
                    else if (status == WebPushSendStatus.Failed)
                    {
                        logger.LogWarning("Web push delivery failed for order {OrderId}.", delivery.OrderId);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    logger.LogWarning("Web push delivery failed for order {OrderId}.", delivery.OrderId);
                }
            }
        }
    }
}
