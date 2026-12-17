using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class CloseBillRequestSchemaTransformer : IOpenApiSchemaTransformer
    {
        public const string ReasonDescription =
            "Required when the bill has a remaining unpaid amount; 3 to 256 trimmed characters with no control characters.";

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null || context.JsonTypeInfo.Type != typeof(CloseBillRequest))
            {
                return Task.CompletedTask;
            }

            if (schema.Properties is { } properties
                && properties.TryGetValue("reason", out var reasonSchema)
                && reasonSchema is OpenApiSchema reason)
            {
                reason.Description = ReasonDescription;
            }

            return Task.CompletedTask;
        }
    }
}
