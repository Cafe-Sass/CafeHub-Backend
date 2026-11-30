using System.Data.Common;
using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Seeding
{
    public static class SeedGuard
    {
        public static Result Validate(
            SeedOptions options,
            string environmentName,
            string? masterConnectionString)
        {
            if (!options.Enabled)
            {
                return Result.Failure(SeedErrors.Disabled());
            }

            if (string.Equals(
                environmentName,
                SeedConfigurationKeys.ProductionEnvironmentName,
                StringComparison.OrdinalIgnoreCase)
                && !options.AllowInProduction)
            {
                return Result.Failure(SeedErrors.ProductionNotAllowed());
            }

            var host = ParseHost(masterConnectionString);
            if (host is null
                || !options.AllowedDatabaseHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
            {
                return Result.Failure(SeedErrors.DatabaseHostNotAllowed());
            }

            return Result.Success();
        }

        private static string? ParseHost(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            try
            {
                var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };

                return builder.TryGetValue("Host", out var value)
                    ? value?.ToString()?.Trim()
                    : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
