using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Notifications
{
    public static class NotificationErrors
    {
        public const string InvalidWorkerIdCode = "Notifications.InvalidWorkerId";
        public const string InvalidLeaseDurationCode = "Notifications.InvalidLeaseDuration";
        public const string InvalidDedupeKeyCode = "Notifications.InvalidDedupeKey";
        public const string AlreadyRecordedCode = "Notifications.AlreadyRecorded";
        public const string SendFailedCode = "Notifications.SendFailed";
        public const string UnsupportedKindCode = "Notifications.UnsupportedKind";
        public const string InvalidStateFilterCode = "Notifications.InvalidStateFilter";

        public static Error InvalidWorkerId()
        {
            return Error.Validation(InvalidWorkerIdCode, "The worker id is required.");
        }

        public static Error InvalidLeaseDuration()
        {
            return Error.Validation(InvalidLeaseDurationCode, "The lease duration must be positive.");
        }

        public static Error InvalidDedupeKey()
        {
            return Error.Validation(InvalidDedupeKeyCode, "The notification dedupe key is required.");
        }

        public static Error AlreadyRecorded()
        {
            return Error.Conflict(AlreadyRecordedCode, "The notification event already has a recorded attempt, so it is not sent again.");
        }

        public static Error SendFailed()
        {
            return Error.Failure(SendFailedCode, "The notification could not be delivered.");
        }

        public static Error UnsupportedKind()
        {
            return Error.Failure(UnsupportedKindCode, "The recorded notification kind is not supported.");
        }

        public static Error InvalidStateFilter()
        {
            return Error.Validation(InvalidStateFilterCode, "The notification state filter is not defined.");
        }
    }
}
