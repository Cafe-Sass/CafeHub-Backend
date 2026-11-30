using CafeHub.Application.Seeding;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedOptionsBinderTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";

        private static IConfiguration CreateConfiguration(Dictionary<string, string?> settings)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();
        }

        [Fact]
        public void Bind_WithConfiguredValues_ReturnsThem()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.EnabledPath] = "true",
                [SeedConfigurationKeys.DemoPasswordPath] = ValidPassword,
                [SeedConfigurationKeys.ProfilePath] = "Small",
                [SeedConfigurationKeys.ProvisioningTimeoutSecondsPath] = "90",
                [$"{SeedConfigurationKeys.AllowedDatabaseHostsPath}:0"] = " localhost ",
                [$"{SeedConfigurationKeys.AllowedDatabaseHostsPath}:1"] = "postgres",
            });

            var options = SeedOptionsBinder.Bind(configuration);

            Assert.True(options.Enabled);
            Assert.Equal(ValidPassword, options.DemoPassword);
            Assert.Equal(SeedConfigurationKeys.SmallProfile, options.Profile);
            Assert.Equal(90, options.ProvisioningTimeoutSeconds);
            Assert.Equal(new[] { "localhost", "postgres" }, options.AllowedDatabaseHosts);
        }

        [Fact]
        public void Bind_WithoutTheSection_ReturnsDisabledDefaults()
        {
            var options = SeedOptionsBinder.Bind(new ConfigurationBuilder().Build());

            Assert.False(options.Enabled);
            Assert.False(options.AllowInProduction);
            Assert.Null(options.DemoPassword);
            Assert.Equal(SeedConfigurationKeys.SmallProfile, options.Profile);
            Assert.Equal(
                SeedConfigurationKeys.DefaultProvisioningTimeoutSeconds,
                options.ProvisioningTimeoutSeconds);
            Assert.Equal(SeedConfigurationKeys.DefaultAllowedDatabaseHosts, options.AllowedDatabaseHosts);
        }

        [Fact]
        public void Bind_WithTheProductionOverrideEnabled_ReturnsIt()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.AllowInProductionPath] = "true",
            });

            var options = SeedOptionsBinder.Bind(configuration);

            Assert.True(options.AllowInProduction);
        }

        [Fact]
        public void Bind_WithAnInvalidProductionOverrideFlag_Throws()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.AllowInProductionPath] = "yes",
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(
                    SeedConfigurationKeys.AllowInProductionPath,
                    StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithNullConfiguration_ReturnsDisabledDefaults()
        {
            var options = SeedOptionsBinder.Bind(null);

            Assert.False(options.Enabled);
            Assert.Null(options.DemoPassword);
        }

        [Fact]
        public void Bind_DeduplicatesAllowedHostsIgnoringCase()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [$"{SeedConfigurationKeys.AllowedDatabaseHostsPath}:0"] = "localhost",
                [$"{SeedConfigurationKeys.AllowedDatabaseHostsPath}:1"] = "LOCALHOST",
                [$"{SeedConfigurationKeys.AllowedDatabaseHostsPath}:2"] = "postgres",
            });

            var options = SeedOptionsBinder.Bind(configuration);

            Assert.Equal(new[] { "localhost", "postgres" }, options.AllowedDatabaseHosts);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("short")]
        [InlineData("nodigits!!Aa")]
        [InlineData("nouppercase1!a")]
        public void Bind_WhenEnabledWithoutAValidDemoPassword_Throws(string? password)
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.EnabledPath] = "true",
                [SeedConfigurationKeys.DemoPasswordPath] = password,
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(SeedConfigurationKeys.DemoPasswordPath, StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WhenDisabled_DoesNotRequireADemoPassword()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.EnabledPath] = "false",
                [SeedConfigurationKeys.DemoPasswordPath] = "",
            });

            var options = SeedOptionsBinder.Bind(configuration);

            Assert.False(options.Enabled);
        }

        [Fact]
        public void Bind_WithAnUnsupportedProfile_Throws()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.ProfilePath] = "Large",
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(SeedConfigurationKeys.ProfilePath, StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithAnInvalidEnabledFlag_Throws()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.EnabledPath] = "yes",
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(SeedConfigurationKeys.EnabledPath, StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("601")]
        [InlineData("not-a-number")]
        public void Bind_WithAnInvalidProvisioningTimeout_Throws(string timeout)
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.ProvisioningTimeoutSecondsPath] = timeout,
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(
                    SeedConfigurationKeys.ProvisioningTimeoutSecondsPath,
                    StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WhenEnabledWithNoAllowedHosts_Throws()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [SeedConfigurationKeys.EnabledPath] = "true",
                [SeedConfigurationKeys.DemoPasswordPath] = ValidPassword,
                [SeedConfigurationKeys.AllowedDatabaseHostsPath] = "",
            });

            var exception = Assert.Throws<InvalidSeedConfigurationException>(
                () => SeedOptionsBinder.Bind(configuration));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains(SeedConfigurationKeys.AllowedDatabaseHostsPath, StringComparison.Ordinal));
        }
    }
}
