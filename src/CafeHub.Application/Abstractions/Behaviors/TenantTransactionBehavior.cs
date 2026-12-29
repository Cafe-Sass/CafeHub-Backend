using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Orders.Contracts;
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
            await unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await next(cancellationToken);
                if (result.IsSuccess)
                {
                    await unitOfWork.CommitTransactionAsync(cancellationToken);
                    await PublishAsync(changes, cancellationToken);
                }
                else
                {
                    changes?.Clear();
                    await unitOfWork.RollbackTransactionAsync(cancellationToken);
                }

                return result;
            }
            catch (Exception)
            {
                changes?.Clear();
                await unitOfWork.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }

        private async Task PublishAsync(IOrderChangeQueue? changes, CancellationToken cancellationToken)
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
    }
}
