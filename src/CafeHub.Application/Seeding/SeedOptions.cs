using CafeHub.Application.Identity;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedOptions
    {
        public bool Enabled { get; set; }

        public string? DemoPassword { get; set; }

        public string Profile { get; set; } = SeedConfigurationKeys.SmallProfile;

        public IReadOnlyList<string> AllowedDatabaseHosts { get; set; } =
            SeedConfigurationKeys.DefaultAllowedDatabaseHosts;

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();

            if (!string.Equals(Profile, SeedConfigurationKeys.SmallProfile, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(
                    $"{SeedConfigurationKeys.ProfilePath} must be '{SeedConfigurationKeys.SmallProfile}'.");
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
