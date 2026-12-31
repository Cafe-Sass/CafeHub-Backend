using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Tenancy;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Abstractions.Behaviors
{
    public sealed class TenantTransactionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull
        where TResponse : Result
    {
        private readonly IServiceProvider serviceProvider;

        public TenantTransactionBehavior(IServiceProvider serviceProvider)
        {
            this.serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            if (request is not ITenantTransactionalCommand)
            {
                return await next(cancellationToken);
            }

            var unitOfWork = serviceProvider.GetRequiredService<ITenantUnitOfWork>();

            if (unitOfWork.HasActiveTransaction)
            {
                return await next(cancellationToken);
            }

            var changes = serviceProvider.GetService<IOrderChangeQueue>();
            var pushes = serviceProvider.GetService<IOrderPushQueue>();
            var insightChanges = serviceProvider.GetService<CafeHub.Application.Insights.Contracts.IInsightChangeQueue>();
            await unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await next(cancellationToken);
                if (result.IsSuccess)
                {
                    await unitOfWork.CommitTransactionAsync(cancellationToken);
                    await PublishAsync(changes, pushes, cancellationToken);
                    await PublishInsightChangesAsync(insightChanges, cancellationToken);
                }
                else
                {
                    changes?.Clear();
                    pushes?.Clear();
                    insightChanges?.Clear();
                    await unitOfWork.RollbackTransactionAsync(cancellationToken);
                }

                return result;
            }
            catch (Exception)
            {
                changes?.Clear();
                pushes?.Clear();
                insightChanges?.Clear();
                await unitOfWork.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }

        private async Task PublishInsightChangesAsync(
            CafeHub.Application.Insights.Contracts.IInsightChangeQueue? insightChanges,
            CancellationToken cancellationToken)
        {
            if (insightChanges is null)
            {
                return;
            }

            var pending = insightChanges.Drain();
            var publisher = serviceProvider.GetService<CafeHub.Application.Insights.Contracts.IInsightChangePublisher>();
            if (publisher is null || pending.Count == 0)
            {
                return;
            }

            var logger = serviceProvider.GetService<ILogger<TenantTransactionBehavior<TRequest, TResponse>>>();
            foreach (var change in pending)
            {
                try
                {
                    await publisher.PublishAsync(change, cancellationToken);
                }
                catch (Exception exception)
                {
                    logger?.LogWarning(exception, "Insight change notification failed after commit.");
                }
            }
        }

        private async Task PublishAsync(
            IOrderChangeQueue? changes,
            IOrderPushQueue? pushes,
            CancellationToken cancellationToken)
        {
            await PublishChangesAsync(changes, cancellationToken);
            EnqueuePushes(pushes);
        }

        private async Task PublishChangesAsync(IOrderChangeQueue? changes, CancellationToken cancellationToken)
        {
            if (changes is null)
            {
                return;
            }

            var pending = changes.Drain();
            var publisher = serviceProvider.GetService<IOrderChangePublisher>();
            if (publisher is null || pending.Count == 0)
            {
                return;
            }

            var logger = serviceProvider.GetService<ILogger<TenantTransactionBehavior<TRequest, TResponse>>>();
            foreach (var change in pending)
            {
                try
                {
                    await publisher.PublishAsync(change, cancellationToken);
                }
                catch (Exception exception)
                {
                    logger?.LogWarning(exception, "Order change notification failed after commit.");
                }
            }
        }

        private void EnqueuePushes(IOrderPushQueue? pushes)
        {
            if (pushes is null)
            {
                return;
            }

            var pending = pushes.Drain();
            if (pending.Count == 0)
            {
                return;
            }

            var options = serviceProvider.GetService<WebPushOptions>();
            var dispatcher = serviceProvider.GetService<IOrderPushDispatcher>();
            if (options is null || !options.IsEnabled || dispatcher is null)
            {
                return;
            }

            var logger = serviceProvider.GetService<ILogger<TenantTransactionBehavior<TRequest, TResponse>>>();
            Guid tenantId;
            try
            {
                tenantId = serviceProvider.GetRequiredService<ITenantContextAccessor>().GetRequired().TenantId;
            }
            catch (Exception exception)
            {
                logger?.LogWarning(exception, "Web push notifications were skipped because the tenant context is missing.");
                return;
            }

            foreach (var push in pending)
            {
                try
                {
                    if (!dispatcher.TryEnqueue(new OrderPushDelivery(
                            tenantId,
                            push.OrderId,
                            push.BranchId,
                            push.StationIds,
                            push.HasUnroutedItems)))
                    {
                        logger?.LogWarning("Web push queue is full; a notification was dropped.");
                    }
                }
                catch (Exception exception)
                {
                    logger?.LogWarning(exception, "Web push notification enqueue failed after commit.");
                }
            }
        }
    }
}
