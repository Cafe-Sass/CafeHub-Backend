namespace CafeHub.Application.Notifications
{
    public static class NotificationRetryConfigurationKeys
    {
        public const string SectionName = "Notifications:Retry";

        public const string MaxAttemptsKey = "MaxAttempts";
        public const string RetryDelaySecondsKey = "RetryDelaySeconds";

        public const string MaxAttemptsPath = SectionName + ":" + MaxAttemptsKey;
        public const string RetryDelaySecondsPath = SectionName + ":" + RetryDelaySecondsKey;
    }
}
