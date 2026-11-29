using CafeHub.Application.Seeding;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedGuardTests
    {
        private const string ValidPassword = "Str0ng!DemoPassword";

        private static SeedOptions CreateOptions(bool enabled = true)
        {
            return new SeedOptions
            {
                Enabled = enabled,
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
                "Host=localhost;Database=cafehub");

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.DisabledCode, result.Error!.Code);
        }

        [Fact]
        public void Validate_InProduction_IsRefused()
        {
            var result = SeedGuard.Validate(
                CreateOptions(),
                SeedConfigurationKeys.ProductionEnvironmentName,
                "Host=localhost;Database=cafehub");

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.ProductionNotAllowedCode, result.Error!.Code);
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
