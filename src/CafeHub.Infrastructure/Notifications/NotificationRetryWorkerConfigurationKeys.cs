namespace CafeHub.Infrastructure.Notifications
{
    public static class NotificationRetryWorkerConfigurationKeys
    {
        public const string SectionName = "Notifications:Worker";

        public const string EnabledKey = "Enabled";
        public const string PollIntervalSecondsKey = "PollIntervalSeconds";
        public const string LeaseSecondsKey = "LeaseSeconds";
        public const string WorkerIdKey = "WorkerId";
    }
}
