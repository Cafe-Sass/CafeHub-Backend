using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Menu.Extraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Menu
{
    internal static class MenuExtractionProviderRegistration
    {
        private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

        internal static void Register(IServiceCollection services, MenuImportOptions options)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(options);

            if (string.Equals(options.Provider, MenuImportProviders.Fake, StringComparison.OrdinalIgnoreCase))
            {
                services.AddScoped<IMenuExtractionProvider, FakeMenuExtractionProvider>();
            }
            else if (string.Equals(
                options.Provider, MenuImportProviders.MenuExtractionApi, StringComparison.OrdinalIgnoreCase))
            {
                services.AddKeyedSingleton<HttpClient>(
                    MenuImportProviders.MenuExtractionApi,
                    (_, _) => CreateHttpClient(options));
                services.AddScoped<IMenuExtractionProvider>(provider => new HttpMenuExtractionProvider(
                    provider.GetRequiredService<IMediaStorage>(),
                    provider.GetRequiredKeyedService<HttpClient>(MenuImportProviders.MenuExtractionApi),
                    provider.GetRequiredService<ILogger<HttpMenuExtractionProvider>>()));
            }
            else
            {
                services.AddScoped<IMenuExtractionProvider, NotConfiguredMenuExtractionProvider>();
            }
        }

        private static HttpClient CreateHttpClient(MenuImportOptions options) =>
            new(new SocketsHttpHandler { PooledConnectionLifetime = ConnectionLifetime })
            {
                BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute),
                Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
            };
    }
}
