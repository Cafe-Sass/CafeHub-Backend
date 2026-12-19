using CafeHub.WebApi.Cors;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Cors
{
    public sealed class CorsOptionsBinderTests
    {
        private static Dictionary<string, string?> CreateTemplateDefaults()
        {
            return new Dictionary<string, string?>
            {
                [CorsConfigurationKeys.AllowCredentialsPath] = "false",
                [CorsConfigurationKeys.MaxAgeSecondsPath] = "600",
            };
        }

        private static IConfiguration CreateConfiguration(Dictionary<string, string?> settings)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();
        }

        private static InvalidCorsConfigurationException BindInvalid(
            Dictionary<string, string?> settings, bool isDevelopment = false)
        {
            var configuration = CreateConfiguration(settings);

            return Assert.Throws<InvalidCorsConfigurationException>(
                () => CorsOptionsBinder.Bind(configuration, isDevelopment));
        }

        [Theory]
        [InlineData("appsettings.json")]
        [InlineData("appsettings.template.json")]
        public void Bind_WithShippedJson_ReturnsTheDocumentedDefaults(string fileName)
        {
            var configuration = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Config", fileName))
                .Build();
            Assert.Contains(configuration.GetSection(CorsConfigurationKeys.AllowedMethodsPath).GetChildren(), child => child.Value == "DELETE");

            var options = CorsOptionsBinder.Bind(configuration);

            Assert.Equal(new[] { "https://cafehub-eight.vercel.app" }, options.AllowedOrigins);
            Assert.Equal(new[] { "GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS" }, options.AllowedMethods);
            Assert.Equal(
                new[] { "Authorization", "Content-Type", "Idempotency-Key", "X-Guest-Device", "X-Correlation-Id" },
                options.AllowedHeaders);
            Assert.Equal(
                new[] { "Location", "Retry-After", "X-Correlation-Id", "Content-Disposition" },
                options.ExposedHeaders);
            Assert.False(options.AllowCredentials);
            Assert.Equal(600, options.MaxAgeSeconds);
        }

        [Fact]
        public void Bind_WithAnExplicitMethodsList_UsesItWithoutAddingDefaults()
        {
            var configuration = CreateConfiguration(new() { [$"{CorsConfigurationKeys.AllowedMethodsPath}:0"] = "GET" });

            Assert.Equal(new[] { "GET" }, CorsOptionsBinder.Bind(configuration).AllowedMethods);
        }

        [Fact]
        public void Bind_WithAMissingSection_AppliesTheDocumentedDefaults()
        {
            var options = CorsOptionsBinder.Bind(new ConfigurationBuilder().Build());

            Assert.Empty(options.AllowedOrigins);
            Assert.False(options.AllowCredentials);
            Assert.Equal(CorsOptions.DefaultMaxAgeSeconds, options.MaxAgeSeconds);
            Assert.Contains("DELETE", options.AllowedMethods);
        }

        [Fact]
        public void Bind_WithNullConfiguration_AppliesTheDocumentedDefaults()
        {
            var options = CorsOptionsBinder.Bind(null);

            Assert.Empty(options.AllowedOrigins);
            Assert.False(options.AllowCredentials);
        }

        [Fact]
        public void Bind_WithAllowedOrigins_ReturnsThem()
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = "https://cafe.example.com";
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:1"] = "http://localhost:5000";

            var options = CorsOptionsBinder.Bind(CreateConfiguration(settings), isDevelopment: true);

            Assert.Equal(2, options.AllowedOrigins.Count);
            Assert.Contains("https://cafe.example.com", options.AllowedOrigins);
            Assert.Contains("http://localhost:5000", options.AllowedOrigins);
        }

        [Theory]
        [InlineData("HTTPS://CAFE.EXAMPLE.COM:443", "https://cafe.example.com")]
        [InlineData("https://CAFE.Example.COM:8443", "https://cafe.example.com:8443")]
        [InlineData("http://LOCALHOST:80", "http://localhost")]
        public void Bind_NormalizesAllowedOrigins(string configuredOrigin, string expectedOrigin)
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = configuredOrigin;

            var options = CorsOptionsBinder.Bind(CreateConfiguration(settings), isDevelopment: true);

            Assert.Equal(new[] { expectedOrigin }, options.AllowedOrigins);
        }

        [Theory]
        [InlineData("http://localhost:5000", "http://localhost:5000")]
        [InlineData("http://127.0.0.1:5000", "http://127.0.0.1:5000")]
        [InlineData("http://cafe.example.com", "http://cafe.example.com")]
        public void Bind_WithDevelopmentHttpOrigin_AcceptsIt(string origin, string expectedOrigin)
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = origin;

            var options = CorsOptionsBinder.Bind(CreateConfiguration(settings), isDevelopment: true);

            Assert.Equal(new[] { expectedOrigin }, options.AllowedOrigins);
        }

        [Theory]
        [InlineData("http://localhost:5000")]
        [InlineData("http://127.0.0.1:5000")]
        [InlineData("http://cafe.example.com")]
        [InlineData("https://*.vercel.app")]
        public void Bind_WithHttpOutsideDevelopmentOrWildcard_FailsStartup(string origin)
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = origin;

            var exception = BindInvalid(settings);

            Assert.Contains(CorsConfigurationKeys.AllowedOriginsPath, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(origin, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WithDuplicateOriginsAfterNormalization_ReturnsDistinctOrigins()
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = "HTTPS://CAFE.EXAMPLE.COM:443";
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:1"] = "https://cafe.example.com";

            var options = CorsOptionsBinder.Bind(CreateConfiguration(settings));

            Assert.Equal(new[] { "https://cafe.example.com" }, options.AllowedOrigins);
        }

        [Fact]
        public void Bind_WithAWildcardOrigin_FailsStartup()
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = "*";

            var exception = BindInvalid(settings);

            Assert.Contains(CorsConfigurationKeys.AllowedOriginsPath, exception.Message, StringComparison.Ordinal);
            Assert.Contains("wildcard", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("*", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WithCredentialsAndNoOrigins_FailsStartup()
        {
            var settings = CreateTemplateDefaults();
            settings[CorsConfigurationKeys.AllowCredentialsPath] = "true";

            var exception = BindInvalid(settings);

            Assert.Contains(CorsConfigurationKeys.AllowCredentialsPath, exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("cafe.example.com")]
        [InlineData("https://cafe.example.com/path")]
        [InlineData("https://cafe.example.com?query=1")]
        [InlineData("https://cafe.example.com/")]
        [InlineData("ftp://cafe.example.com")]
        public void Bind_WithAnInvalidOrigin_FailsStartup(string invalidOrigin)
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = invalidOrigin;

            var exception = BindInvalid(settings);

            Assert.Contains(CorsConfigurationKeys.AllowedOriginsPath, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(invalidOrigin, exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("86401")]
        public void Bind_WithAMaxAgeOutsideTheConfiguredRange_FailsStartup(string invalidMaxAgeSeconds)
        {
            var settings = CreateTemplateDefaults();
            settings[CorsConfigurationKeys.MaxAgeSecondsPath] = invalidMaxAgeSeconds;

            var exception = BindInvalid(settings);

            Assert.Contains(
                $"{CorsConfigurationKeys.MaxAgeSecondsPath} must be between {CorsOptions.MinMaxAgeSeconds} and {CorsOptions.MaxMaxAgeSeconds}",
                exception.Message,
                StringComparison.Ordinal);
            Assert.DoesNotContain($"but was {invalidMaxAgeSeconds}", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_WithMultipleInvalidValues_ReportsEveryProblem()
        {
            var settings = CreateTemplateDefaults();
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = "*";
            settings[$"{CorsConfigurationKeys.AllowedOriginsPath}:1"] = "not-a-uri";

            var exception = BindInvalid(settings);

            Assert.True(exception.Problems.Count >= 2);
            Assert.All(
                exception.Problems,
                problem => Assert.Contains(CorsConfigurationKeys.AllowedOriginsPath, problem, StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithANonIntegerMaxAge_FailsStartupWithoutEchoingIt()
        {
            var settings = CreateTemplateDefaults();
            settings[CorsConfigurationKeys.MaxAgeSecondsPath] = "ten minutes";

            var exception = BindInvalid(settings);

            Assert.Contains(CorsConfigurationKeys.MaxAgeSecondsPath, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("ten minutes", exception.Message, StringComparison.Ordinal);
        }
    }
}
