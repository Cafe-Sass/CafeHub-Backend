using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Menu
{
    public static class MenuImportOptionsBinder
    {
        public static MenuImportOptions Bind(IConfiguration? configuration)
        {
            var section = configuration
                ?.GetSection(MenuImportConfigurationKeys.SectionName)
                .GetSection(MenuImportConfigurationKeys.MenuImportSectionName);
            var options = new MenuImportOptions();
            var provider = section?[MenuImportConfigurationKeys.ProviderKey];

            if (!string.IsNullOrWhiteSpace(provider))
            {
                options.Provider = provider;
            }

            if (!string.Equals(options.Provider, MenuImportProviders.None, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(options.Provider, MenuImportProviders.Fake, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidMenuImportConfigurationException(
                    new[]
                    {
                        $"{MenuImportConfigurationKeys.ProviderPath}: The configured provider is not supported. Use 'None' or 'Fake' until the AI service is published.",
                    });
            }

            return options;
        }
    }
}
