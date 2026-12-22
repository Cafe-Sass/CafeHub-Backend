using System.Globalization;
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

            var isNone = Is(options.Provider, MenuImportProviders.None);
            var isFake = Is(options.Provider, MenuImportProviders.Fake);
            var isApi = Is(options.Provider, MenuImportProviders.MenuExtractionApi);

            if (!isNone && !isFake && !isApi)
            {
                throw new InvalidMenuImportConfigurationException(
                    new[]
                    {
                        $"{MenuImportConfigurationKeys.ProviderPath}: The configured provider is not supported. Use 'None', 'Fake' or 'MenuExtractionApi'.",
                    });
            }

            if (isApi)
            {
                BindApi(section, options);
            }

            return options;
        }

        private static void BindApi(IConfigurationSection? section, MenuImportOptions options)
        {
            var api = section?.GetSection(MenuImportConfigurationKeys.ApiSectionName);
            var problems = new List<string>();

            var baseUrl = api?[MenuImportConfigurationKeys.BaseUrlKey]?.Trim();
            if (TryNormalizeBaseUrl(baseUrl, out var normalized))
            {
                options.BaseUrl = normalized;
            }
            else
            {
                problems.Add(
                    $"{MenuImportConfigurationKeys.BaseUrlPath}: A valid absolute https URL is required (http is allowed only for localhost).");
            }

            var timeout = api?[MenuImportConfigurationKeys.TimeoutSecondsKey];
            if (!string.IsNullOrWhiteSpace(timeout))
            {
                if (int.TryParse(timeout, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                    && seconds is >= MenuImportOptions.MinTimeoutSeconds and <= MenuImportOptions.MaxTimeoutSeconds)
                {
                    options.TimeoutSeconds = seconds;
                }
                else
                {
                    problems.Add(
                        $"{MenuImportConfigurationKeys.TimeoutSecondsPath}: The timeout must be a whole number of seconds from 1 to 300.");
                }
            }

            if (problems.Count > 0)
            {
                throw new InvalidMenuImportConfigurationException(problems);
            }
        }

        private static bool TryNormalizeBaseUrl(string? value, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                return false;
            }

            var isHttps = uri.Scheme == Uri.UriSchemeHttps;
            var isLocalHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
            if (!isHttps && !isLocalHttp)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(uri.Query)
                || !string.IsNullOrEmpty(uri.Fragment)
                || !string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }

            var absolute = uri.AbsoluteUri;
            normalized = absolute.EndsWith('/') ? absolute : absolute + "/";
            return true;
        }

        private static bool Is(string value, string expected) =>
            string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
    }
}
