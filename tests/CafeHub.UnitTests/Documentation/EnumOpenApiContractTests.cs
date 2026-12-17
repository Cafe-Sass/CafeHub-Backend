using System.Text.Json;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.UnitTests.Serialization;
using CafeHub.WebApi;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class EnumOpenApiContractTests
    {
        [Fact]
        public async Task EveryControllerReachableEnum_IsAStringEnumSchemaWithMemberNames()
        {
            var document = await GenerateAsync();
            var schemas = document.Components!.Schemas!;

            foreach (var enumType in ApiEnumContractReflection.CollectReachableEnums())
            {
                Assert.True(
                    schemas.TryGetValue(enumType.Name, out var component),
                    $"Missing enum schema component '{enumType.Name}'.");
                var schema = Assert.IsType<OpenApiSchema>(component);
                var expectedNames = Enum.GetNames(enumType);

                Assert.Equal(JsonSchemaType.String, schema.Type);
                Assert.NotNull(schema.Enum);
                Assert.Equal(
                    expectedNames,
                    schema.Enum!.Select(value => value!.GetValue<string>()).ToArray());
                Assert.False(string.IsNullOrWhiteSpace(schema.Description));
                foreach (var name in expectedNames)
                {
                    Assert.Contains(name, schema.Description, StringComparison.Ordinal);
                }
            }

            foreach (var (name, schema) in schemas)
            {
                AssertNoNumericEnum(schema, name);
            }

            var stationSchema = Assert.IsType<OpenApiSchema>(
                schemas[nameof(ProductStationAssignmentResponse)]);
            var routing = Assert.IsType<OpenApiSchemaReference>(
                stationSchema.Properties!["routingState"]);
            Assert.Equal(nameof(ProductRoutingState), routing.Reference.Id);
        }

        [Fact]
        public async Task OnboardingStatusResponse_DocumentsPublicVocabularyAndTerminalValues()
        {
            var document = await GenerateAsync();
            var schema = Assert.IsType<OpenApiSchema>(
                document.Components!.Schemas![nameof(OnboardingStatusResponse)]);
            var status = Assert.IsType<OpenApiSchema>(schema.Properties!["status"]);
            string[] expected =
            [
                OnboardingStatusValues.Registered,
                OnboardingStatusValues.AwaitingReview,
                OnboardingStatusValues.Approved,
                OnboardingStatusValues.Provisioning,
                OnboardingStatusValues.Ready,
                OnboardingStatusValues.Rejected,
                OnboardingStatusValues.Failed,
            ];

            Assert.Equal(JsonSchemaType.String, status.Type);
            Assert.Equal(
                expected,
                status.Enum!.Select(value => value!.GetValue<string>()).ToArray());
            Assert.Equal(OnboardingStatusSchemaTransformer.StatusDescription, status.Description);
            Assert.Contains("Terminal values: ready, rejected, failed.", status.Description, StringComparison.Ordinal);
            foreach (var value in expected)
            {
                Assert.Contains(value, status.Description, StringComparison.Ordinal);
            }

            var operation = document.Paths!["/api/v1/onboarding/requests/{id}/status"].Operations![HttpMethod.Get];
            var response = operation.Responses!["200"];
            Assert.NotNull(response.Content);
            Assert.NotEmpty(response.Content!);
        }

        private static async Task<OpenApiDocument> GenerateAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services
                .AddControllers()
                .AddApplicationPart(typeof(TenantOrdersController).Assembly)
                .AddApiSerialization();
            builder.Services.AddApiDocumentation();
            await using var application = builder.Build();
            application.MapControllers();
            var generator = application.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
            return await generator.GetOpenApiDocumentAsync();
        }

        private static void AssertNoNumericEnum(IOpenApiSchema schema, string path)
        {
            if (schema is OpenApiSchemaReference reference)
            {
                return;
            }

            if (schema is not OpenApiSchema openApi)
            {
                return;
            }

            if (openApi.Enum is { Count: > 0 } values)
            {
                Assert.False(
                    openApi.Type.HasValue && openApi.Type.Value.HasFlag(JsonSchemaType.Integer),
                    $"Enum schema '{path}' must not use the integer type.");
                Assert.All(values, value =>
                    Assert.Equal(JsonValueKind.String, value!.GetValueKind()));
            }

            if (openApi.Properties is { } properties)
            {
                foreach (var (name, property) in properties)
                {
                    AssertNoNumericEnum(property, $"{path}.{name}");
                }
            }

            if (openApi.Items is { } items)
            {
                AssertNoNumericEnum(items, $"{path}[]");
            }

            foreach (var nested in openApi.OneOf ?? [])
            {
                AssertNoNumericEnum(nested, $"{path}|oneOf");
            }

            foreach (var nested in openApi.AnyOf ?? [])
            {
                AssertNoNumericEnum(nested, $"{path}|anyOf");
            }

            foreach (var nested in openApi.AllOf ?? [])
            {
                AssertNoNumericEnum(nested, $"{path}|allOf");
            }
        }
    }
}
