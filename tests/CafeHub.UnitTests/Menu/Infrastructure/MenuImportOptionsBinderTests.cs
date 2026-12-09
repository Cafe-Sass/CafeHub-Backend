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
    }
}
