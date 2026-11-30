using CafeHub.Application.Seeding;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedGuardTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";
        private const string AllowedConnectionString = "Host=localhost;Database=cafehub";

        private static SeedOptions CreateOptions(
            bool enabled = true,
            bool allowInProduction = false)
        {
            return new SeedOptions
            {
                Enabled = enabled,
                AllowInProduction = allowInProduction,
                DemoPassword = ValidPassword,
                AllowedDatabaseHosts = new[] { "localhost", "postgres" },
            };
        }

        [Fact]
        public void Validate_WhenDisabled_IsRefused()
        {
            var result = SeedGuard.Validate(
                CreateOptions(enabled: false),
                "Development",
                AllowedConnectionString);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DisabledCode, result.Error!.Code);
        }

        [Fact]
        public void Validate_WhenDisabled_InProductionWithTheOverride_IsStillRefused()
        {
            var result = SeedGuard.Validate(
                CreateOptions(enabled: false, allowInProduction: true),
                SeedConfigurationKeys.ProductionEnvironmentName,
                AllowedConnectionString);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DisabledCode, result.Error!.Code);
        }

        [Fact]
        public void Validate_InProduction_WithoutTheOverride_IsRefused()
        {
            var result = SeedGuard.Validate(
                CreateOptions(),
                SeedConfigurationKeys.ProductionEnvironmentName,
                AllowedConnectionString);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.ProductionNotAllowedCode, result.Error!.Code);
        }

        [Fact]
        public void Validate_InProduction_WithTheOverrideAndAnAllowedHost_Succeeds()
        {
            var result = SeedGuard.Validate(
                CreateOptions(allowInProduction: true),
                SeedConfigurationKeys.ProductionEnvironmentName,
                AllowedConnectionString);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public void Validate_InProduction_WithTheOverrideAndADisallowedHost_IsRefused()
        {
            var result = SeedGuard.Validate(
                CreateOptions(allowInProduction: true),
                SeedConfigurationKeys.ProductionEnvironmentName,
                "Host=db.production.example;Database=cafehub");

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, result.Error!.Code);
        }

        [Theory]
        [InlineData("Development", false, true)]
        [InlineData("Staging", false, true)]
        [InlineData("Production", false, false)]
        [InlineData("Production", true, true)]
        public void Validate_FollowsTheEnvironmentAndOverrideMatrix(
            string environmentName,
            bool allowInProduction,
            bool expectedAllowed)
        {
            var result = SeedGuard.Validate(
                CreateOptions(allowInProduction: allowInProduction),
                environmentName,
                AllowedConnectionString);

            Assert.Equal(expectedAllowed, result.IsSuccess);

            if (!expectedAllowed)
            {
                Assert.Equal(SeedErrors.ProductionNotAllowedCode, result.Error!.Code);
            }
        }

        [Theory]
        [InlineData("Host=localhost;Database=cafehub")]
        [InlineData("host=POSTGRES;database=cafehub")]
        public void Validate_WithAnAllowedHost_Succeeds(string connectionString)
        {
            var result = SeedGuard.Validate(CreateOptions(), "Development", connectionString);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public void Validate_WithAHostOutsideTheAllowList_IsRefusedWithoutEchoingTheHost()
        {
            const string Host = "db.production.example";

            var result = SeedGuard.Validate(
                CreateOptions(),
                "Development",
                $"Host={Host};Database=cafehub");

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, result.Error!.Code);
            Assert.DoesNotContain(Host, result.Error!.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not a connection string")]
        [InlineData("Database=cafehub")]
        public void Validate_WithoutAUsableMasterConnectionString_IsRefused(string? connectionString)
        {
            var result = SeedGuard.Validate(CreateOptions(), "Development", connectionString);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, result.Error!.Code);
        }
    }
}
