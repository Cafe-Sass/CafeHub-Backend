using CafeHub.Application.Notifications;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Notifications
{
    public static class NotificationRetryOptionsBinder
    {
        public static NotificationRetryOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?.GetSection(NotificationRetryConfigurationKeys.SectionName);

            var options = new NotificationRetryOptions
            {
                MaxAttempts = ReadInt32(section, NotificationRetryConfigurationKeys.MaxAttemptsKey, fallback: 3),
                RetryDelaySeconds = ReadDelays(section),
            };

            var problems = options.Validate();
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Invalid {NotificationRetryConfigurationKeys.SectionName} configuration: {string.Join("; ", problems)}");
            }

            return options;
        }

        private static IReadOnlyList<int> ReadDelays(IConfiguration? section)
        {
            var raw = section?[NotificationRetryConfigurationKeys.RetryDelaySecondsKey];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new NotificationRetryOptions().RetryDelaySeconds;
            }

            var delays = new List<int>();
            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(part, out var seconds))
                {
                    throw new InvalidOperationException(
                        $"{NotificationRetryConfigurationKeys.RetryDelaySecondsPath} must be a comma-separated list of integer seconds.");
                }

                delays.Add(seconds);
            }

            return delays;
        }

        private static int ReadInt32(IConfiguration? section, string key, int fallback)
        {
            var raw = section?[key];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return fallback;
            }

            if (int.TryParse(raw, out var value))
            {
                return value;
            }

            throw new InvalidOperationException(
                $"{NotificationRetryConfigurationKeys.SectionName}:{key} must be an integer value.");
        }
    }
}
