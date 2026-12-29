using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.PushNotifications.DTOs;

namespace CafeHub.Application.PushNotifications.Commands
{
    public sealed record SubscribePushCommand : ICommand<PushSubscriptionResponse>
    {
        public string? Endpoint { get; init; }

        public long? ExpirationTime { get; init; }

        public string? P256dh { get; init; }

        public string? Auth { get; init; }
    }
}
