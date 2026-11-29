using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.Seeding
{
    public static class SeedUrls
    {
        public static (string Path, string Url) Build(IConfiguration configuration, string path)
        {
            var baseUrl = configuration[SeedConfigurationKeys.PublicAppBaseUrlKey];

            return Uri.TryCreate(baseUrl, UriKind.Absolute, out var origin)
                ? (path, new Uri(origin, path).AbsoluteUri)
                : (path, path);
        }
    }
}
