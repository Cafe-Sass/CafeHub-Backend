namespace CafeHub.Application.Notifications
{
    public sealed class NotificationRetryOptions
    {
        public int MaxAttempts { get; set; } = 3;

        public IReadOnlyList<int> RetryDelaySeconds { get; set; } = [60, 300, 1800];

        /// <summary>
        /// The delay after the given number of completed attempts, or <c>null</c> when the attempt
        /// count reached <see cref="MaxAttempts"/> and the record must be abandoned instead of retried.
        /// </summary>
        public TimeSpan? GetDelayAfter(int attemptsMade)
        {
            if (attemptsMade < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attemptsMade), "At least one attempt must have been made.");
            }

            if (attemptsMade >= MaxAttempts || RetryDelaySeconds.Count == 0)
            {
                return null;
            }

            var index = Math.Min(attemptsMade - 1, RetryDelaySeconds.Count - 1);
            return TimeSpan.FromSeconds(RetryDelaySeconds[index]);
        }

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();

            if (MaxAttempts < 1 || MaxAttempts > 10)
            {
                problems.Add($"{NotificationRetryConfigurationKeys.SectionName}:{NotificationRetryConfigurationKeys.MaxAttemptsKey} must be between 1 and 10.");
            }

            if (RetryDelaySeconds is null || RetryDelaySeconds.Count == 0)
            {
                problems.Add($"{NotificationRetryConfigurationKeys.SectionName}:{NotificationRetryConfigurationKeys.RetryDelaySecondsKey} must list at least one delay.");
                return problems;
            }

            if (RetryDelaySeconds.Count < MaxAttempts - 1)
            {
                problems.Add($"{NotificationRetryConfigurationKeys.SectionName}:{NotificationRetryConfigurationKeys.RetryDelaySecondsKey} must list one delay per retry.");
            }

            for (var index = 0; index < RetryDelaySeconds.Count; index++)
            {
                if (RetryDelaySeconds[index] < 1 || RetryDelaySeconds[index] > 86400)
                {
                    problems.Add($"{NotificationRetryConfigurationKeys.SectionName}:{NotificationRetryConfigurationKeys.RetryDelaySecondsKey} values must be between 1 and 86400 seconds.");
                    break;
                }

                if (index > 0 && RetryDelaySeconds[index] <= RetryDelaySeconds[index - 1])
                {
                    problems.Add($"{NotificationRetryConfigurationKeys.SectionName}:{NotificationRetryConfigurationKeys.RetryDelaySecondsKey} values must grow.");
                    break;
                }
            }

            return problems;
        }
    }
}
