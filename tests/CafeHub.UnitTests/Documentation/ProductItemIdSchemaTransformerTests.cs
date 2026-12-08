using System.Text.Json;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class ProductItemIdSchemaTransformerTests
    {
        [Theory]
        [InlineData(typeof(CreateProductSizeRequest))]
        [InlineData(typeof(CreateProductAddonRequest))]
        [InlineData(typeof(ProductTagInput))]
        public async Task Transform_ForAProductItem_MakesIdOptionalNullableAndDescribed(Type type)
        {
            var schema = ItemSchema();

            await TransformAsync(schema, type);

            Assert.NotNull(schema.Required);
            Assert.DoesNotContain("id", schema.Required);
            Assert.Contains("name", schema.Required);
            var id = Assert.IsType<OpenApiSchema>(schema.Properties!["id"]);
            Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, id.Type);
            Assert.Equal(ProductItemIdSchemaTransformer.IdDescription, id.Description);
        }

        [Fact]
        public async Task Transform_ForAnUnrelatedSchema_LeavesItUnchanged()
        {
            var schema = ItemSchema();

            await TransformAsync(schema, typeof(UpdateProductRequest));

            Assert.NotNull(schema.Required);
            Assert.Contains("id", schema.Required);
            var id = Assert.IsType<OpenApiSchema>(schema.Properties!["id"]);
            Assert.Equal(JsonSchemaType.String, id.Type);
            Assert.Null(id.Description);
        }

        private static OpenApiSchema ItemSchema()
        {
            return new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string> { "id", "name" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["id"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                    ["name"] = new OpenApiSchema { Type = JsonSchemaType.String },
                },
            };
        }

        private static Task TransformAsync(OpenApiSchema schema, Type type)
        {
            var transformer = new ProductItemIdSchemaTransformer();
            return transformer.TransformAsync(schema, CreateContext(type), CancellationToken.None);
        }

        private static OpenApiSchemaTransformerContext CreateContext(Type type)
        {
            return new OpenApiSchemaTransformerContext
            {
                DocumentName = "v1",
                ParameterDescription = null,
                JsonTypeInfo = JsonSerializerOptions.Default.GetTypeInfo(type),
                JsonPropertyInfo = null,
                ApplicationServices = new ServiceCollection().BuildServiceProvider(),
            };
        }
    }
}
