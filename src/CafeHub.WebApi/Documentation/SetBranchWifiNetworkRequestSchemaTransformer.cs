using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class SetBranchWifiNetworkRequestSchemaTransformer : IOpenApiSchemaTransformer
    {
        public const string SecurityDescription =
            "Optional. When provided, must be None, WPA, or WEP (case-insensitive); numeric enum values 0, 1, and 2 are also accepted. Required when ssid is not blank.";

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null || context.JsonTypeInfo.Type != typeof(SetBranchWifiNetworkRequest))
            {
                return Task.CompletedTask;
            }

            if (schema.Properties is { } properties
                && properties.TryGetValue("security", out var securitySchema)
                && securitySchema is OpenApiSchema security)
            {
                security.Description = SecurityDescription;
            }

            return Task.CompletedTask;
        }
    }
}
