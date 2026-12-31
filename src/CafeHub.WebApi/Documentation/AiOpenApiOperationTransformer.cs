using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class AiOpenApiOperationTransformer : IOpenApiOperationTransformer
    {
        public Task TransformAsync(
            OpenApiOperation operation,
            OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(operation);

            if (context?.Description is not { } description
                || !string.Equals(description.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)
                || description.RelativePath is not { Length: > 0 } relativePath
                || !AiOpenApiExamples.ByPath.TryGetValue(Normalize(relativePath), out var example))
            {
                return Task.CompletedTask;
            }

            operation.Security =
            [
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(
                        AiOpenApiDocumentTransformer.SchemeName,
                        context.Document,
                        null)] = new List<string>(),
                },
            ];

            if (operation.Responses is not null
                && operation.Responses.TryGetValue("200", out var response)
                && response.Content is not null
                && response.Content.TryGetValue("application/json", out var mediaType))
            {
                mediaType.Example = JsonNode.Parse(example);
            }

            return Task.CompletedTask;
        }

        private static string Normalize(string relativePath) =>
            relativePath.StartsWith('/') ? relativePath : "/" + relativePath;
    }
}
