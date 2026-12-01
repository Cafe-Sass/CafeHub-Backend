using CafeHub.Application.Upgrades;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Upgrades
{
    public static class TenantSchemaReconciliationOptionsBinder
    {
        public static TenantSchemaReconciliationOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?.GetSection(TenantSchemaReconciliationConfigurationKeys.SectionName);

            var options = new TenantSchemaReconciliationOptions
            {
                Enabled = ReadBoolean(section, TenantSchemaReconciliationConfigurationKeys.EnabledKey),
                IntervalSeconds = ReadInt32(section, TenantSchemaReconciliationConfigurationKeys.IntervalSecondsKey, fallback: 300),
                MaxRunsPerTick = ReadInt32(section, TenantSchemaReconciliationConfigurationKeys.MaxRunsPerTickKey, fallback: 10),
            };

            var problems = options.Validate();
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Invalid {TenantSchemaReconciliationConfigurationKeys.SectionName} configuration: {string.Join("; ", problems)}");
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
                $"{TenantSchemaReconciliationConfigurationKeys.SectionName}:{key} must be a boolean value.");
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
                $"{TenantSchemaReconciliationConfigurationKeys.SectionName}:{key} must be an integer value.");
        }
    }
}
