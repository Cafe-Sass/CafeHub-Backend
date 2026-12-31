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
                || description.HttpMethod is not { Length: > 0 }
                || description.RelativePath is not { Length: > 0 } relativePath)
            {
                return Task.CompletedTask;
            }

            var path = AiOpenApiDocumentTransformer.Normalize(relativePath);
            var example = AiOpenApiExamples.ByPath.GetValueOrDefault(path);
            var requestExample = AiOpenApiExamples.RequestByPath.GetValueOrDefault(path);
            if (example is null && requestExample is null)
            {
                return Task.CompletedTask;
            }

            var schemeName = AiOpenApiDocumentTransformer.IsDismissPath(path)
                ? BearerSecurityTransformer.SchemeName
                : AiOpenApiDocumentTransformer.SchemeName;
            operation.Security =
            [
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(schemeName, context.Document, null)] = new List<string>(),
                },
            ];

            if (operation.Responses is not null
                && example is not null
                && operation.Responses.TryGetValue("200", out var response)
                && response.Content is not null
                && response.Content.TryGetValue("application/json", out var mediaType))
            {
                mediaType.Example = JsonNode.Parse(example);
            }

            if (requestExample is not null
                && operation.RequestBody?.Content is not null
                && operation.RequestBody.Content.TryGetValue("application/json", out var requestMediaType))
            {
                requestMediaType.Example = JsonNode.Parse(requestExample);
            }

            return Task.CompletedTask;
        }
    }
}
