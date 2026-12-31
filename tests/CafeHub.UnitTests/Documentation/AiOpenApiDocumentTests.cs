using CafeHub.WebApi;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class AiOpenApiDocumentTests
    {
        private static readonly string[] ExpectedPaths =
        [
            "/t/{slug}/api/v1/ai/branches",
            "/t/{slug}/api/v1/ai/orders",
            "/t/{slug}/api/v1/ai/menu/items",
            "/t/{slug}/api/v1/ai/sales/summary",
            "/t/{slug}/api/v1/ai/sales/items",
            "/t/{slug}/api/v1/ai/payments/exceptions",
            "/t/{slug}/api/v1/ai/wifi/summary",
            "/t/{slug}/api/v1/ai/inventory/stock",
            "/t/{slug}/api/v1/ai/inventory/movements",
            "/t/{slug}/api/v1/ai/staff/attendance",
        ];

        [Fact]
        public async Task AiDocumentContainsOnlyAiRoutesWithOneExampleResponsePerEndpoint()
        {
            await using var application = CreateApplication();
            var document = await ReadAiDocumentAsync(application);

            Assert.Equal(ExpectedPaths.OrderBy(path => path, StringComparer.Ordinal), document.Paths!.Keys.OrderBy(path => path, StringComparer.Ordinal));
            Assert.All(document.Paths!.Keys, path =>
                Assert.StartsWith(AiOpenApiDocumentTransformer.AiPathPrefix, path, StringComparison.Ordinal));
            Assert.DoesNotContain("/t/{slug}/api/v1/branches", document.Paths!.Keys);

            var scheme = Assert.IsType<OpenApiSecurityScheme>(
                document.Components!.SecuritySchemes![AiOpenApiDocumentTransformer.SchemeName],
                exactMatch: false);
            Assert.Equal(SecuritySchemeType.ApiKey, scheme.Type);
            Assert.Equal(ParameterLocation.Header, scheme.In);
            Assert.Equal("X-AI-Key", scheme.Name);

            foreach (var path in ExpectedPaths)
            {
                var operation = document.Paths![path].Operations![HttpMethod.Get];
                var response = operation.Responses!["200"];
                var mediaType = response.Content!["application/json"];
                Assert.NotNull(mediaType.Example);
                Assert.NotNull(operation.Security);
                Assert.Contains(
                    operation.Security!,
                    requirement => requirement.Keys.Any(key =>
                        key is OpenApiSecuritySchemeReference reference
                        && reference.Reference.Id == AiOpenApiDocumentTransformer.SchemeName));
            }
        }

        [Fact]
        public async Task AiDocumentIsMappedAtTheOpenApiRouteWhenDocumentationIsExposed()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
            });
            builder.Services.AddApiDocumentation();
            await using var app = builder.Build();
            app.MapApiDocumentation();

            var routes = ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(endpoint => endpoint.RoutePattern.RawText)
                .ToArray();
            Assert.Contains("/openapi/{documentName}.json", routes);
        }

        private static WebApplication CreateApplication()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantAiBranchesController).Assembly);
            builder.Services.AddApiDocumentation();
            var application = builder.Build();
            application.MapControllers();
            return application;
        }

        private static async Task<OpenApiDocument> ReadAiDocumentAsync(WebApplication application)
        {
            var generator = application.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
                AiOpenApiDocumentTransformer.DocumentName);
            return await generator.GetOpenApiDocumentAsync();
        }
    }
}
