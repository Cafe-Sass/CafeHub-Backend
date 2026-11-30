using CafeHub.Infrastructure.Provisioning;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Provisioning.Infrastructure
{
    public sealed class TenantSchemaInitializerOptionsTests
    {
        private static IConfiguration CreateConfiguration(
            string? adminConnectionString,
            string? creatorAdminConnectionString = null)
        {
            var settings = new Dictionary<string, string?>
            {
                [$"{TenantSchemaInitializerConfigurationKeys.SectionName}:{TenantSchemaInitializerConfigurationKeys.AdminConnectionStringKey}"] = adminConnectionString,
                [$"{TenantDatabaseCreatorConfigurationKeys.SectionName}:{TenantDatabaseCreatorConfigurationKeys.AdminConnectionStringKey}"] = creatorAdminConnectionString,
            };

            return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        }

        [Fact]
        public void Bind_WithValidConnectionString_ReturnsTheBoundOptions()
        {
            var configuration = CreateConfiguration("Host=localhost;Database=postgres");

            var options = TenantSchemaInitializerOptionsBinder.Bind(configuration);

            Assert.Equal("Host=localhost;Database=postgres", options.AdminConnectionString);
        }

        [Fact]
        public void Bind_WithAnEmptyAdminConnectionString_FailsWithoutEchoingTheValue()
        {
            var configuration = CreateConfiguration("");

            var exception = Assert.Throws<InvalidOperationException>(
                () => TenantSchemaInitializerOptionsBinder.Bind(configuration));

            Assert.Contains("AdminConnectionString", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WithAMissingSection_Throws()
        {
            var configuration = new ConfigurationBuilder().Build();

            var exception = Assert.Throws<InvalidOperationException>(
                () => TenantSchemaInitializerOptionsBinder.Bind(configuration));

            Assert.Contains("AdminConnectionString", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Validate_ReportsMissingConnectionString_WithoutEchoingTheValue()
        {
            var options = new TenantSchemaInitializerOptions();

            var problems = options.Validate();

            Assert.Contains(problems, problem => problem.Contains("AdminConnectionString", StringComparison.Ordinal));
            Assert.DoesNotContain(problems, problem => problem.Contains("Host=", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithTheSameServerAndDifferentCredentials_ReturnsTheBoundOptions()
        {
            var configuration = CreateConfiguration(
                "Host=cafehub-db;Port=5432;Database=postgres;Username=initializer;Password=one",
                "Host=cafehub-db;Port=5432;Database=postgres;Username=creator;Password=two");

            var options = TenantSchemaInitializerOptionsBinder.Bind(configuration);

            Assert.Equal(
                "Host=cafehub-db;Port=5432;Database=postgres;Username=initializer;Password=one",
                options.AdminConnectionString);
        }

        [Fact]
        public void Bind_WhenTheCreatorAndInitializerTargetDifferentServers_ThrowsWithoutEchoingTheValues()
        {
            var configuration = CreateConfiguration(
                "Host=initializer-host;Port=5432;Username=initializer;Password=secret-one",
                "Host=creator-host;Port=5432;Username=creator;Password=secret-two");

            var exception = Assert.Throws<InvalidOperationException>(
                () => TenantSchemaInitializerOptionsBinder.Bind(configuration));

            Assert.Contains("same PostgreSQL server", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("initializer-host", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("creator-host", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-one", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-two", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WhenTheCreatorAndInitializerTargetDifferentPorts_ThrowsWithoutEchoingTheValues()
        {
            var configuration = CreateConfiguration(
                "Host=cafehub-db;Port=5433;Username=initializer;Password=secret-one",
                "Host=cafehub-db;Port=5432;Username=creator;Password=secret-two");

            var exception = Assert.Throws<InvalidOperationException>(
                () => TenantSchemaInitializerOptionsBinder.Bind(configuration));

            Assert.Contains("same PostgreSQL server", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-one", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-two", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WithAnInvalidConnectionString_FailsWithoutEchoingTheValue()
        {
            var configuration = CreateConfiguration(
                "not-a-connection-string",
                "Host=cafehub-db;Port=5432;Username=creator;Password=secret-two");

            var exception = Assert.Throws<InvalidOperationException>(
                () => TenantSchemaInitializerOptionsBinder.Bind(configuration));

            Assert.Contains("valid PostgreSQL connection strings", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("not-a-connection-string", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-two", exception.Message, StringComparison.Ordinal);
        }
    }
}
