using Npgsql;

namespace CafeHub.Infrastructure.Provisioning
{
    public static class TenantAdminConnectionTargetValidator
    {
        public static IReadOnlyList<string> Validate(
            string creatorAdminConnectionString,
            string initializerAdminConnectionString)
        {
            var problems = new List<string>();

            if (string.IsNullOrWhiteSpace(creatorAdminConnectionString)
                || string.IsNullOrWhiteSpace(initializerAdminConnectionString))
            {
                return problems;
            }

            if (!TryReadTarget(creatorAdminConnectionString, out var creatorHost, out var creatorPort)
                || !TryReadTarget(initializerAdminConnectionString, out var initializerHost, out var initializerPort))
            {
                problems.Add(
                    $"{TenantDatabaseCreatorConfigurationKeys.SectionName}:{TenantDatabaseCreatorConfigurationKeys.AdminConnectionStringKey} and {TenantSchemaInitializerConfigurationKeys.SectionName}:{TenantSchemaInitializerConfigurationKeys.AdminConnectionStringKey} must be valid PostgreSQL connection strings.");
                return problems;
            }

            if (!string.Equals(creatorHost, initializerHost, StringComparison.OrdinalIgnoreCase)
                || creatorPort != initializerPort)
            {
                problems.Add(
                    $"{TenantDatabaseCreatorConfigurationKeys.SectionName}:{TenantDatabaseCreatorConfigurationKeys.AdminConnectionStringKey} and {TenantSchemaInitializerConfigurationKeys.SectionName}:{TenantSchemaInitializerConfigurationKeys.AdminConnectionStringKey} must target the same PostgreSQL server and port.");
            }

            return problems;
        }

        private static bool TryReadTarget(string connectionString, out string host, out int port)
        {
            host = string.Empty;
            port = 0;

            try
            {
                var builder = new NpgsqlConnectionStringBuilder(connectionString);
                host = builder.Host?.Trim() ?? string.Empty;
                port = builder.Port;
            }
            catch (Exception exception) when (exception is ArgumentException or FormatException)
            {
                return false;
            }

            return host.Length > 0;
        }
    }
}
