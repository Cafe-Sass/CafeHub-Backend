using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class AiOpenApiDocumentTransformer : IOpenApiDocumentTransformer
    {
        public const string DocumentName = "ai";
        public const string SchemeName = "AiServiceKey";
        public const string AiPathPrefix = "/t/{slug}/api/v1/ai/";

        public Task TransformAsync(
            OpenApiDocument document,
            OpenApiDocumentTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(document);

            if (document.Paths is not null)
            {
                foreach (var path in document.Paths.Keys
                    .Where(key => !key.StartsWith(AiPathPrefix, StringComparison.Ordinal))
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
                    "Read-only tenant data endpoints for the CafeHub AI service. Every route is scoped to one cafe by its slug in the path and authenticates with the X-AI-Key header. Dates are yyyy-MM-dd in the cafe time zone; to is exclusive; maximum range is 366 days.",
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

            return Task.CompletedTask;
        }
    }
}
