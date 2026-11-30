using CafeHub.Application.Identity;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedOptions
    {
        public bool Enabled { get; set; }

        public bool AllowInProduction { get; set; }

        public string? DemoPassword { get; set; }

        public string Profile { get; set; } = SeedConfigurationKeys.SmallProfile;

        public IReadOnlyList<string> AllowedDatabaseHosts { get; set; } =
            SeedConfigurationKeys.DefaultAllowedDatabaseHosts;

        public int ProvisioningTimeoutSeconds { get; set; } =
            SeedConfigurationKeys.DefaultProvisioningTimeoutSeconds;

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();

            if (!string.Equals(Profile, SeedConfigurationKeys.SmallProfile, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(
                    $"{SeedConfigurationKeys.ProfilePath} must be '{SeedConfigurationKeys.SmallProfile}'.");
            }

            if (ProvisioningTimeoutSeconds is < 1 or > 600)
            {
                problems.Add(
                    $"{SeedConfigurationKeys.ProvisioningTimeoutSecondsPath} must be between 1 and 600.");
            }

            if (Enabled && AllowedDatabaseHosts.Count == 0)
            {
                problems.Add(
                    $"{SeedConfigurationKeys.AllowedDatabaseHostsPath} must list at least one database host when seeding is enabled.");
            }

            if (Enabled && !NewPasswordPolicy.IsValid(DemoPassword))
            {
                problems.Add(
                    $"{SeedConfigurationKeys.DemoPasswordPath} must be set to a password that satisfies the password policy. {NewPasswordPolicy.Requirements}");
            }

            return problems;
        }
    }
}
