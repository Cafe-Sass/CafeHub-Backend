using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Notifications
{
    public static class NotificationRetryWorkerOptionsBinder
    {
        public static NotificationRetryWorkerOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?.GetSection(NotificationRetryWorkerConfigurationKeys.SectionName);

            var options = new NotificationRetryWorkerOptions
            {
                Enabled = ReadBoolean(section, NotificationRetryWorkerConfigurationKeys.EnabledKey),
                PollIntervalSeconds = ReadInt32(section, NotificationRetryWorkerConfigurationKeys.PollIntervalSecondsKey, fallback: 5),
                LeaseSeconds = ReadInt32(section, NotificationRetryWorkerConfigurationKeys.LeaseSecondsKey, fallback: 300),
                WorkerId = string.IsNullOrWhiteSpace(section?[NotificationRetryWorkerConfigurationKeys.WorkerIdKey])
                    ? $"{Environment.MachineName}-{Guid.CreateVersion7():N}"
                    : section[NotificationRetryWorkerConfigurationKeys.WorkerIdKey]!,
            };

            var problems = options.Validate();
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Invalid {NotificationRetryWorkerConfigurationKeys.SectionName} configuration: {string.Join("; ", problems)}");
            }

            return options;
        }

        private static bool ReadBoolean(IConfiguration? section, string key)
        {
            var raw = section?[key];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            if (bool.TryParse(raw, out var value))
            {
                return value;
            }

            throw new InvalidOperationException(
                $"{NotificationRetryWorkerConfigurationKeys.SectionName}:{key} must be a boolean value.");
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
                $"{NotificationRetryWorkerConfigurationKeys.SectionName}:{key} must be an integer value.");
        }
    }
}
