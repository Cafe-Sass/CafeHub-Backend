using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.PushNotifications.DTOs;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.PushNotifications.Commands
{
    public sealed class SubscribePushCommandHandler(
        WebPushOptions options,
        IPushSubscriptionStore store,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContextAccessor,
        TimeProvider timeProvider)
        : ICommandHandler<SubscribePushCommand, PushSubscriptionResponse>
    {
        public async Task<Result<PushSubscriptionResponse>> Handle(
            SubscribePushCommand command,
            CancellationToken cancellationToken)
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
                return Result.Failure<PushSubscriptionResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            if (!options.IsEnabled)
            {
                return Result.Failure<PushSubscriptionResponse>(PushNotificationsErrors.Disabled());
            }

            var expiresAt = command.ExpirationTime is { } milliseconds
                ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                : (DateTimeOffset?)null;
            var id = await store.UpsertAsync(
                userId.Value,
                command.Endpoint!,
                command.P256dh!,
                command.Auth!,
                expiresAt,
                timeProvider.GetUtcNow(),
                cancellationToken);

            return Result.Success(new PushSubscriptionResponse(id));
        }
    }
}
