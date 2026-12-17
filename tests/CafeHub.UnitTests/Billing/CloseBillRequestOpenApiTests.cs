using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Billing
{
    public sealed class CloseBillRequestOpenApiTests
    {
        [Fact]
        public async Task CloseBillRequestSchemaDocumentsTheConditionalReasonRequirement()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantBillsController).Assembly);
            builder.Services.AddOpenApi(options =>
                options.AddSchemaTransformer(new CloseBillRequestSchemaTransformer()));
            await using var application = builder.Build();
            application.MapControllers();
            var generator = application.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
            var document = await generator.GetOpenApiDocumentAsync();
            var schema = document.Components!.Schemas![nameof(CloseBillRequest)];

            Assert.Equal(CloseBillRequestSchemaTransformer.ReasonDescription, schema.Properties!["reason"].Description);
        }
    }
}
