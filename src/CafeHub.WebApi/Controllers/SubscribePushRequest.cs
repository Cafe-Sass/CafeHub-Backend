namespace CafeHub.WebApi.Controllers
{
    public sealed class SubscribePushRequest
    {
        public string? Endpoint { get; init; }

        public long? ExpirationTime { get; init; }

        public PushSubscriptionKeysRequest? Keys { get; init; }
    }

    public sealed class PushSubscriptionKeysRequest
    {
        public string? P256dh { get; init; }

        public string? Auth { get; init; }
    }
}
