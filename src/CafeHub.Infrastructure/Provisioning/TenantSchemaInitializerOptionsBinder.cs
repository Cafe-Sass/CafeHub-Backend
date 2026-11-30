using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Provisioning
{
    public static class TenantSchemaInitializerOptionsBinder
    {
        public static TenantSchemaInitializerOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?.GetSection(TenantSchemaInitializerConfigurationKeys.SectionName);

            var options = new TenantSchemaInitializerOptions
            {
                AdminConnectionString = section?[TenantSchemaInitializerConfigurationKeys.AdminConnectionStringKey] ?? string.Empty,
            };

            var problems = new List<string>(options.Validate());

            var creatorAdminConnectionString = configuration?
                .GetSection(TenantDatabaseCreatorConfigurationKeys.SectionName)[TenantDatabaseCreatorConfigurationKeys.AdminConnectionStringKey] ?? string.Empty;
            problems.AddRange(TenantAdminConnectionTargetValidator.Validate(
                creatorAdminConnectionString,
                options.AdminConnectionString));
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Invalid {TenantSchemaInitializerConfigurationKeys.SectionName} configuration: {string.Join("; ", problems)}");
            }

            return options;
        }
    }
}
