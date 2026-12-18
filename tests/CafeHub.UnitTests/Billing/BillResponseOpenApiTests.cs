using CafeHub.Application.Billing.DTOs;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Billing
{
    public sealed class BillResponseOpenApiTests
    {
        [Fact]
        public async Task BillResponsesExposeReceiptIdAsANullableUuid()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantBillsController).Assembly);
            builder.Services.AddOpenApi();
            await using var application = builder.Build();
            application.MapControllers();
            var generator = application.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
            var document = await generator.GetOpenApiDocumentAsync();

            var schema = Assert.IsType<OpenApiSchema>(document.Components!.Schemas![nameof(BillDetail)]);
            Assert.True(schema.Properties!.ContainsKey("receiptId"));
            var receiptId = Assert.IsType<OpenApiSchema>(schema.Properties!["receiptId"]);
            Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, receiptId.Type);
            Assert.Equal("uuid", receiptId.Format);

            string[] existing =
            [
                "id",
                "branchId",
                "tableId",
                "status",
                "publicReference",
                "openedAt",
                "closedAt",
                "closeReason",
                "totalAmount",
                "paidAmount",
                "remainingAmount",
                "settlementType",
                "groups",
            ];
            Assert.All(existing, property => Assert.True(schema.Properties!.ContainsKey(property)));

            var get = document.Paths!["/t/{slug}/api/v1/bills/{billId}"].Operations![HttpMethod.Get];
            var close = document.Paths!["/t/{slug}/api/v1/bills/{billId}/close"].Operations![HttpMethod.Post];
            foreach (var operation in new[] { get, close })
            {
                var response = operation.Responses!["200"];
                Assert.True(response.Content!.TryGetValue("application/json", out var mediaType));
                var responseSchema = Assert.IsType<OpenApiSchemaReference>(mediaType!.Schema);
                Assert.Equal(nameof(BillDetail), responseSchema.Reference.Id);
            }
        }
    }
}
