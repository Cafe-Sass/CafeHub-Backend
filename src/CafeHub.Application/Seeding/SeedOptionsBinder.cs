using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.Seeding
{
    public static class SeedOptionsBinder
    {
        public static SeedOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?.GetSection(SeedConfigurationKeys.SectionName);
            var options = new SeedOptions();
            var problems = new List<string>();

            var rawEnabled = section?[SeedConfigurationKeys.EnabledKey];
            if (!string.IsNullOrWhiteSpace(rawEnabled))
            {
                if (bool.TryParse(rawEnabled, out var enabled))
                {
                    options.Enabled = enabled;
                }
                else
                {
                    problems.Add($"{SeedConfigurationKeys.EnabledPath} is not a valid boolean.");
                }
            }

            var rawAllowInProduction = section?[SeedConfigurationKeys.AllowInProductionKey];
            if (!string.IsNullOrWhiteSpace(rawAllowInProduction))
            {
                if (bool.TryParse(rawAllowInProduction, out var allowInProduction))
                {
                    options.AllowInProduction = allowInProduction;
                }
                else
                {
                    problems.Add(
                        $"{SeedConfigurationKeys.AllowInProductionPath} is not a valid boolean.");
                }
            }

            var rawProfile = section?[SeedConfigurationKeys.ProfileKey];
            if (!string.IsNullOrWhiteSpace(rawProfile))
            {
                options.Profile = rawProfile.Trim();
            }

            var rawTimeout = section?[SeedConfigurationKeys.ProvisioningTimeoutSecondsKey];
            if (!string.IsNullOrWhiteSpace(rawTimeout))
            {
                if (int.TryParse(
                    rawTimeout,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var provisioningTimeoutSeconds))
                {
                    options.ProvisioningTimeoutSeconds = provisioningTimeoutSeconds;
                }
                else
                {
                    problems.Add(
                        $"{SeedConfigurationKeys.ProvisioningTimeoutSecondsPath} is not a valid 32-bit integer.");
                }
            }

            var hostsSection = section?.GetSection(SeedConfigurationKeys.AllowedDatabaseHostsKey);
            if (hostsSection is not null && hostsSection.Exists())
            {
                options.AllowedDatabaseHosts = hostsSection
                    .GetChildren()
                    .Select(child => child.Value?.Trim())
                    .Where(host => !string.IsNullOrEmpty(host))
                    .Select(host => host!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            options.DemoPassword = section?[SeedConfigurationKeys.DemoPasswordKey];

            problems.AddRange(options.Validate());
            if (problems.Count > 0)
            {
                throw new InvalidSeedConfigurationException(problems);
            }

            return options;
        }
    }
}
