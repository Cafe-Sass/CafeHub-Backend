using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.PushNotifications
{
    public static class PushNotificationsErrors
    {
        public const string DisabledCode = "PushNotifications.Disabled";
        public const string SubscriptionNotFoundCode = "PushNotifications.SubscriptionNotFound";

        public static Error Disabled() =>
            Error.ServiceUnavailable(DisabledCode, "Web push notifications are not configured.");

        public static Error SubscriptionNotFound() =>
            Error.NotFound(SubscriptionNotFoundCode, "The push subscription was not found.");
    }
}
