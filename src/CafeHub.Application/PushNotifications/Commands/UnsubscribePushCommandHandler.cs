using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.PushNotifications.Commands
{
    public sealed class UnsubscribePushCommandHandler(
        IPushSubscriptionStore store,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContextAccessor)
        : ICommandHandler<UnsubscribePushCommand>
    {
        public async Task<Result> Handle(UnsubscribePushCommand command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var tenantContext = tenantContextAccessor.GetRequired();
            var userId = currentUser.UserId;
            if (!currentUser.IsAuthenticated
                || userId is null
                || userId == Guid.Empty
                || currentUser.TenantId is null
                || currentUser.TenantId != tenantContext.TenantId
                || !tenantContext.IsActive)
            {
                return Result.Failure(AuthErrors.CurrentTenantUserUnavailable());
            }

            var deleted = await store.DeleteOwnAsync(command.Id, userId.Value, cancellationToken);
            return deleted
                ? Result.Success()
                : Result.Failure(PushNotificationsErrors.SubscriptionNotFound());
        }
    }
}
