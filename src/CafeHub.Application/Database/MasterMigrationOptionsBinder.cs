using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.Database
{
    public static class MasterMigrationOptionsBinder
    {
        public static MasterMigrationOptions Bind(IConfiguration? configuration)
        {
            var options = new MasterMigrationOptions();
            var rawValue = configuration?.GetSection(MasterMigrationConfigurationKeys.SectionName)
                [MasterMigrationConfigurationKeys.ApplyOnStartupKey];

            if (!string.IsNullOrWhiteSpace(rawValue))
            {
                if (bool.TryParse(rawValue, out var applyOnStartup))
                {
                    options.ApplyOnStartup = applyOnStartup;
                }
                else
                {
                    throw new InvalidMasterMigrationConfigurationException(
                        [$"{MasterMigrationConfigurationKeys.ApplyOnStartupPath} is not a valid boolean."]);
                }
            }

            return options;
        }
    }
}
