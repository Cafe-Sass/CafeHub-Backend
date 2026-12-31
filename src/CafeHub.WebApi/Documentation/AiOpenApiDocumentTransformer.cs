using System.Text.RegularExpressions;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class AiOpenApiDocumentTransformer : IOpenApiDocumentTransformer
    {
        public const string DocumentName = "ai";
        public const string SchemeName = "AiServiceKey";
        public const string AiPathPrefix = "/t/{slug}/api/v1/ai/";
        public const string DismissPath = "/t/{slug}/api/v1/insights/{id}/dismiss";

        private static readonly Regex RouteConstraintPattern = new(
            @"\{([^}:]+):[^}]+\}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public Task TransformAsync(
            OpenApiDocument document,
            OpenApiDocumentTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(document);

            if (document.Paths is not null)
            {
                foreach (var path in document.Paths.Keys
                    .Where(key => !IsAiDocumentPath(key))
                    .ToArray())
                {
                    document.Paths.Remove(path);
                }
            }

            document.Info = new OpenApiInfo
            {
                Title = "CafeHub AI API",
                Version = "v1",
                Description =
                    "Tenant data endpoints for the CafeHub AI service. Every route is scoped to one cafe by its slug in the path. Read endpoints and POST /t/{slug}/api/v1/ai/insights authenticate with the X-AI-Key header. POST /t/{slug}/api/v1/insights/{id}/dismiss authenticates with a tenant bearer token that has the insights.view permission. Read dates are yyyy-MM-dd in the cafe time zone; to is exclusive; maximum range is 366 days. Realtime clients connect to /t/{slug}/hubs/insights with a tenant bearer token and receive the ids-only InsightCardsChanged event { runId, cardIds, changedAt } after commit and refetch GET /t/{slug}/api/v1/insights.",
            };

            var components = document.Components ??= new OpenApiComponents();
            components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = "X-AI-Key",
                Description = "AI service key issued for this cafe by the platform admin.",
            };
            components.SecuritySchemes[BearerSecurityTransformer.SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Tenant JWT access token with the insights.view permission.",
            };

            return Task.CompletedTask;
        }

        internal static bool IsDismissPath(string relativePath) =>
            string.Equals(Normalize(relativePath), DismissPath, StringComparison.OrdinalIgnoreCase);

        internal static string Normalize(string relativePath)
        {
            var withSlash = relativePath.StartsWith('/') ? relativePath : "/" + relativePath;
            return RouteConstraintPattern.Replace(withSlash, "{$1}");
        }

        private static bool IsAiDocumentPath(string key) =>
            key.StartsWith(AiPathPrefix, StringComparison.Ordinal)
            || IsDismissPath(key);
    }
}
