using CafeHub.Application.Media;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class UploadLimitsOpenApiTests
    {
        [Fact]
        public async Task UploadEndpoints_DocumentTheSharedSizeAndContentTypeLimits()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantMenuImportsController).Assembly);
            builder.Services.AddOpenApi(options =>
                options.AddOperationTransformer(new UploadLimitsOperationTransformer()));
            await using var application = builder.Build();
            application.MapControllers();
            var generator = application.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
            var document = await generator.GetOpenApiDocumentAsync();

            Verify(document, "/t/{slug}/api/v1/cafe-profile/logo", HttpMethod.Put, "file", MediaPurpose.BrandingImage);
            Verify(document, "/t/{slug}/api/v1/promotions/banners", HttpMethod.Post, "image", MediaPurpose.BrandingImage);
            Verify(document, "/t/{slug}/api/v1/guest/bills/{billReference}/payment-proofs", HttpMethod.Post, "image", MediaPurpose.PaymentProof);
            Verify(document, "/t/{slug}/api/v1/guest/bills/{billReference}/refund-requests", HttpMethod.Post, "evidence", MediaPurpose.RefundEvidence);
            Verify(document, "/t/{slug}/api/v1/menu/imports", HttpMethod.Post, "file", MediaPurpose.MenuImport);
        }

        private static void Verify(
            OpenApiDocument document,
            string path,
            HttpMethod method,
            string propertyName,
            MediaPurpose purpose)
        {
            var operation = document.Paths![path].Operations![method];
            var schema = Assert.IsType<OpenApiSchema>(
                operation.RequestBody!.Content!["multipart/form-data"].Schema);
            var property = Assert.Single(
                schema.Properties!,
                entry => string.Equals(entry.Key, propertyName, StringComparison.OrdinalIgnoreCase));
            var expected = MediaUploadLimits.Describe(purpose, MediaUploadLimits.MaxFileBytes);
            Assert.Equal(expected, property.Value.Description);

            using var output = new StringWriter();
            document.SerializeAs(OpenApiSpecVersion.OpenApi3_0, new OpenApiJsonWriter(output));
            Assert.Contains(expected, output.ToString(), StringComparison.Ordinal);
        }
    }
}
