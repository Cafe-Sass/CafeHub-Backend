using System.Text.Json.Nodes;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class SetBranchProductAvailabilityRequestSchemaTransformer : IOpenApiSchemaTransformer
    {
        public const string ReasonDescription =
            "Defaults to and must be exactly manual (lowercase). Any other value, including other availability reason codes, returns 400.";

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null
                || context.JsonTypeInfo.Type != typeof(SetBranchProductAvailabilityRequest))
            {
                return Task.CompletedTask;
            }

            if (schema.Properties is { } properties
                && properties.TryGetValue("reason", out var reasonSchema)
                && reasonSchema is OpenApiSchema reason)
            {
                reason.Enum = [JsonValue.Create(BranchProductAvailabilityReasons.Manual)!];
                reason.Description = ReasonDescription;
            }

            return Task.CompletedTask;
        }
    }
}
