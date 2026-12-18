using CafeHub.WebApi;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class RequestDocumentationOpenApiTests
    {
        private const string GuestNameRuleDescription =
            "Required. After trimming, must be 1 to 64 characters, with no control characters; the submitted value must not contain any digit (phone numbers are rejected).";

        private const string RefundGuestNameDescription =
            "Optional. Stored trimmed; blank or whitespace-only values are stored as null. No length, digit, or control-character validation is applied to this field on refund requests.";

        private const string WifiSecurityDescription =
            "Optional. When provided, must be None, WPA, or WEP (case-insensitive); numeric enum values 0, 1, and 2 are also accepted. Required when ssid is not blank.";

        private const string AvailabilityReasonDescription =
            "Defaults to and must be exactly manual (lowercase). Any other value, including other availability reason codes, returns 400.";

        [Fact]
        public async Task WifiNetworkRequest_DocumentsAcceptedSecurityValuesAndCasing()
        {
            var document = await GenerateAsync();
            var schema = RequestSchema(
                document,
                "/t/{slug}/api/v1/branches/{branchId}/wifi/network",
                HttpMethod.Put,
                "application/json");
            var security = Property(schema, "security");

            Assert.Equal(WifiSecurityDescription, security.Description);
            Assert.Contains("None", security.Description, StringComparison.Ordinal);
            Assert.Contains("WPA", security.Description, StringComparison.Ordinal);
            Assert.Contains("WEP", security.Description, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AvailabilityRequest_DocumentsOnlyTheManualReason()
        {
            var document = await GenerateAsync();
            var schema = RequestSchema(
                document,
                "/t/{slug}/api/v1/branches/{branchId}/menu/availability/products/{productId}",
                HttpMethod.Put,
                "application/json");
            var reason = Property(schema, "reason");

            Assert.Equal(AvailabilityReasonDescription, reason.Description);
            Assert.Equal(
                ["manual"],
                reason.Enum!.Select(value => value!.GetValue<string>()).ToArray());
        }

        [Fact]
        public async Task EveryRequestSchemaWithAGuestDisplayName_DocumentsItsActualRule()
        {
            var document = await GenerateAsync();
            var orderedRequests = new[]
            {
                ("/t/{slug}/api/v1/guest/orders", "application/json"),
                ("/t/{slug}/api/v1/orders/assisted", "application/json"),
                ("/t/{slug}/api/v1/guest/wifi/{code}/orders", "application/json"),
            };

            foreach (var (path, contentType) in orderedRequests)
            {
                var schema = RequestSchema(document, path, HttpMethod.Post, contentType);
                var guestName = Property(schema, "guestDisplayName");
                Assert.Equal(GuestNameRuleDescription, guestName.Description);
            }

            var refundSchema = RequestSchema(
                document,
                "/t/{slug}/api/v1/guest/bills/{billReference}/refund-requests",
                HttpMethod.Post,
                "multipart/form-data");
            var refundGuestName = Property(refundSchema, "guestDisplayName");
            Assert.Equal(RefundGuestNameDescription, refundGuestName.Description);
        }

        private static OpenApiSchema Property(OpenApiSchema schema, string name)
        {
            var property = Assert.Single(
                schema.Properties!,
                entry => string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase));
            return Assert.IsType<OpenApiSchema>(property.Value);
        }

        private static OpenApiSchema RequestSchema(
            OpenApiDocument document,
            string path,
            HttpMethod method,
            string contentType)
        {
            var operation = document.Paths![path].Operations![method];
            var schema = operation.RequestBody!.Content![contentType].Schema!;
            return Resolve(document, schema);
        }

        private static OpenApiSchema Resolve(OpenApiDocument document, IOpenApiSchema schema)
        {
            if (schema is OpenApiSchemaReference reference)
            {
                return Resolve(document, document.Components!.Schemas![reference.Reference.Id!]);
            }

            return Assert.IsType<OpenApiSchema>(schema);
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
    }
}
