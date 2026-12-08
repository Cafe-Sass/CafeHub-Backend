using CafeHub.Domain.Tenants;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    /// <summary>
    /// Documents the "id" member of product sizes, add-ons and tags as optional and nullable: create
    /// rejects a value, while update keeps an existing item with its id and creates one when the id is
    /// omitted or null. Only the generated document changes; request models and binding are untouched.
    /// </summary>
    public sealed class ProductItemIdSchemaTransformer : IOpenApiSchemaTransformer
    {
        public const string IdDescription =
            "Omit on create. On update send the existing id to keep the item, or omit/null to add a new one.";

        private static readonly HashSet<Type> ItemTypes =
        [
            typeof(CreateProductSizeRequest),
            typeof(CreateProductAddonRequest),
            typeof(ProductTagInput),
        ];

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null || !ItemTypes.Contains(context.JsonTypeInfo.Type))
            {
                return Task.CompletedTask;
            }

            schema.Required?.Remove("id");

            if (schema.Properties is { } properties
                && properties.TryGetValue("id", out var idSchema)
                && idSchema is OpenApiSchema id)
            {
                if (id.Type is { } type)
                {
                    id.Type = type | JsonSchemaType.Null;
                }

                id.Description = IdDescription;
            }

            return Task.CompletedTask;
        }
    }
}
