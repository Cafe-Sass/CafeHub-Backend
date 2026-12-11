using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Infrastructure.Menu;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    public sealed class MenuExtractionProviderRegistrationTests
    {
        [Fact]
        public void None_RegistersTheNotConfiguredProvider()
        {
            var services = new ServiceCollection();

            MenuExtractionProviderRegistration.Register(
                services, new MenuImportOptions { Provider = MenuImportProviders.None });

            Assert.Equal(typeof(NotConfiguredMenuExtractionProvider), Descriptor(services).ImplementationType);
        }

        [Fact]
        public void Fake_RegistersTheFakeProvider()
        {
            var services = new ServiceCollection();

            MenuExtractionProviderRegistration.Register(
                services, new MenuImportOptions { Provider = MenuImportProviders.Fake });

            Assert.Equal(typeof(FakeMenuExtractionProvider), Descriptor(services).ImplementationType);
        }

        [Theory]
        [InlineData("MenuExtractionApi")]
        [InlineData("menuextractionapi")]
        public void MenuExtractionApi_RegistersTheHttpProvider(string provider)
        {
            var services = ApiServices(provider);

            using var root = services.BuildServiceProvider();
            using var scope = root.CreateScope();

            Assert.IsType<HttpMenuExtractionProvider>(
                scope.ServiceProvider.GetRequiredService<IMenuExtractionProvider>());
        }

        [Fact]
        public void MenuExtractionApi_ConfiguresASingleSharedHttpClient()
        {
            var services = ApiServices(MenuImportProviders.MenuExtractionApi);

            using var root = services.BuildServiceProvider();
            var first = root.GetRequiredKeyedService<HttpClient>(MenuImportProviders.MenuExtractionApi);
            var second = root.GetRequiredKeyedService<HttpClient>(MenuImportProviders.MenuExtractionApi);

            Assert.Same(first, second);
            Assert.Equal(new Uri("https://ocr.example.com/"), first.BaseAddress);
            Assert.Equal(TimeSpan.FromSeconds(45), first.Timeout);
        }

        [Fact]
        public void MenuExtractionApi_DoesNotRegisterAnUnkeyedHttpClient()
        {
            var services = ApiServices(MenuImportProviders.MenuExtractionApi);

            Assert.DoesNotContain(services, d => d.ServiceType == typeof(HttpClient) && !d.IsKeyedService);
        }

        private static ServiceDescriptor Descriptor(IServiceCollection services) =>
            Assert.Single(services, d => d.ServiceType == typeof(IMenuExtractionProvider));

        private static ServiceCollection ApiServices(string provider)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IMediaStorage>(new StubMediaStorage());
            services.AddSingleton<ILogger<HttpMenuExtractionProvider>>(
                NullLogger<HttpMenuExtractionProvider>.Instance);

            MenuExtractionProviderRegistration.Register(
                services,
                new MenuImportOptions
                {
                    Provider = provider,
                    BaseUrl = "https://ocr.example.com/",
                    TimeoutSeconds = 45,
                });
            return services;
        }
    }
}
