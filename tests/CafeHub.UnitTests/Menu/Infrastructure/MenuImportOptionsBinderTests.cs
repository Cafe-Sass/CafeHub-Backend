using CafeHub.Infrastructure.Menu;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    public sealed class MenuImportOptionsBinderTests
    {
        [Fact]
        public void Bind_MissingSection_DefaultsToTheNoneProvider()
        {
            var options = MenuImportOptionsBinder.Bind(new ConfigurationBuilder().Build());

            Assert.Equal(MenuImportProviders.None, options.Provider);
        }

        [Theory]
        [InlineData("None")]
        [InlineData("none")]
        [InlineData("Fake")]
        [InlineData("fake")]
        public void Bind_SupportedProviders_AreAccepted(string provider)
        {
            var options = MenuImportOptionsBinder.Bind(Configuration(provider));

            Assert.Equal(provider, options.Provider);
        }

        [Theory]
        [InlineData("OpenAi")]
        [InlineData("Azure")]
        [InlineData("MenuImport")]
        public void Bind_UnsupportedProvider_FailsStartupWithSafeMessage(string provider)
        {
            var exception = Assert.Throws<InvalidMenuImportConfigurationException>(
                () => MenuImportOptionsBinder.Bind(Configuration(provider)));

            var problem = Assert.Single(exception.Problems);
            Assert.Contains(MenuImportConfigurationKeys.ProviderPath, problem, StringComparison.Ordinal);
            Assert.Contains("Use 'None', 'Fake' or 'MenuExtractionApi'", problem, StringComparison.Ordinal);
        }

        private static IConfiguration Configuration(string provider) =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MenuImportConfigurationKeys.ProviderPath] = provider,
                })
                .Build();
        [Fact]
        public void Bind_MenuExtractionApi_ReadsTheBaseUrlAndTimeout()
        {
            var options = MenuImportOptionsBinder.Bind(ApiConfiguration("https://ocr.example.com", "30"));

            Assert.Equal(MenuImportProviders.MenuExtractionApi, options.Provider);
            Assert.Equal("https://ocr.example.com/", options.BaseUrl);
            Assert.Equal(30, options.TimeoutSeconds);
        }

        [Fact]
        public void Bind_MenuExtractionApi_DefaultsTheTimeoutWhenMissing()
        {
            var options = MenuImportOptionsBinder.Bind(ApiConfiguration("https://ocr.example.com"));

            Assert.Equal(MenuImportOptions.DefaultTimeoutSeconds, options.TimeoutSeconds);
        }

        [Fact]
        public void Bind_MenuExtractionApi_ProviderNameIsCaseInsensitive()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MenuImportConfigurationKeys.ProviderPath] = "menuextractionapi",
                    [MenuImportConfigurationKeys.BaseUrlPath] = "https://ocr.example.com",
                })
                .Build();

            var options = MenuImportOptionsBinder.Bind(configuration);

            Assert.Equal("https://ocr.example.com/", options.BaseUrl);
        }

        [Fact]
        public void Bind_MenuExtractionApi_KeepsABasePathAndAddsTheTrailingSlash()
        {
            var options = MenuImportOptionsBinder.Bind(ApiConfiguration("https://ocr.example.com/api"));

            Assert.Equal("https://ocr.example.com/api/", options.BaseUrl);
        }

        [Theory]
        [InlineData("http://localhost:8000")]
        [InlineData("http://127.0.0.1:8000")]
        public void Bind_MenuExtractionApi_AllowsPlainHttpOnlyForLoopback(string baseUrl)
        {
            var options = MenuImportOptionsBinder.Bind(ApiConfiguration(baseUrl));

            Assert.StartsWith("http://", options.BaseUrl, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("ocr.example.com")]
        [InlineData("/relative/path")]
        [InlineData("ftp://ocr.example.com")]
        [InlineData("http://ocr.example.com")]
        [InlineData("https://user:pass@ocr.example.com")]
        [InlineData("https://ocr.example.com/?key=1")]
        public void Bind_MenuExtractionApi_InvalidBaseUrl_FailsStartup(string? baseUrl)
        {
            var exception = Assert.Throws<InvalidMenuImportConfigurationException>(
                () => MenuImportOptionsBinder.Bind(ApiConfiguration(baseUrl)));

            var problem = Assert.Single(exception.Problems);
            Assert.Contains(MenuImportConfigurationKeys.BaseUrlPath, problem, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("abc")]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("301")]
        public void Bind_MenuExtractionApi_InvalidTimeout_FailsStartup(string timeout)
        {
            var exception = Assert.Throws<InvalidMenuImportConfigurationException>(
                () => MenuImportOptionsBinder.Bind(ApiConfiguration("https://ocr.example.com", timeout)));

            var problem = Assert.Single(exception.Problems);
            Assert.Contains(MenuImportConfigurationKeys.TimeoutSecondsPath, problem, StringComparison.Ordinal);
        }

        [Fact]
        public void Bind_MenuExtractionApi_ReportsEveryProblemAtOnce()
        {
            var exception = Assert.Throws<InvalidMenuImportConfigurationException>(
                () => MenuImportOptionsBinder.Bind(ApiConfiguration(null, "abc")));

            Assert.Equal(2, exception.Problems.Count);
        }

        [Fact]
        public void Bind_NoneAndFake_IgnoreTheApiSection()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MenuImportConfigurationKeys.ProviderPath] = MenuImportProviders.Fake,
                    [MenuImportConfigurationKeys.BaseUrlPath] = "not a url",
                })
                .Build();

            var options = MenuImportOptionsBinder.Bind(configuration);

            Assert.Equal(string.Empty, options.BaseUrl);
        }

        private static IConfiguration ApiConfiguration(string? baseUrl, string? timeoutSeconds = null)
        {
            var values = new Dictionary<string, string?>
            {
                [MenuImportConfigurationKeys.ProviderPath] = MenuImportProviders.MenuExtractionApi,
                [MenuImportConfigurationKeys.BaseUrlPath] = baseUrl,
            };
            if (timeoutSeconds is not null)
            {
                values[MenuImportConfigurationKeys.TimeoutSecondsPath] = timeoutSeconds;
            }

            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }
    }
}
