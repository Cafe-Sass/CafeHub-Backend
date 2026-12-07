using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class RequiredIdempotencyKeyHeaderTransformerTests
    {
        private const string HeaderDescription =
            "Required. 8 to 64 characters using only ASCII letters, digits, hyphen, or underscore.";

        [Fact]
        public async Task Transform_ForAListedPath_MarksTheHeaderRequiredWithTheFormat()
        {
            var header = Header("Idempotency-Key");

            await TransformAsync(
                Operation(header),
                "/t/{slug}/api/v1/inventory/branches/{branchId}/batches");

            Assert.True(header.Required);
            Assert.Equal(HeaderDescription, header.Description);
        }

        [Fact]
        public async Task Transform_ForAListedPathWithRouteConstraints_StillMatches()
        {
            var header = Header("Idempotency-Key");

            await TransformAsync(
                Operation(header),
                "t/{slug}/api/v1/bills/{billId:guid}/payments/cash");

            Assert.True(header.Required);
            Assert.Equal(HeaderDescription, header.Description);
        }

        [Fact]
        public async Task Transform_ForTheOnboardingPaymentPath_MarksTheHeaderRequired()
        {
            var header = Header("Idempotency-Key");

            await TransformAsync(
                Operation(header),
                "/api/v1/onboarding/requests/{id}/payments");

            Assert.True(header.Required);
            Assert.Equal(HeaderDescription, header.Description);
        }

        [Fact]
        public async Task Transform_ForAnUnlistedPath_LeavesTheHeaderUnchanged()
        {
            var header = Header("Idempotency-Key");

            await TransformAsync(
                Operation(header),
                "/t/{slug}/api/v1/branches");

            Assert.False(header.Required);
            Assert.Null(header.Description);
        }

        [Fact]
        public async Task Transform_ForANonPostOperation_LeavesTheHeaderUnchanged()
        {
            var header = Header("Idempotency-Key");

            await TransformAsync(
                Operation(header),
                "/t/{slug}/api/v1/inventory/branches/{branchId}/batches",
                "GET");

            Assert.False(header.Required);
            Assert.Null(header.Description);
        }

        [Fact]
        public async Task Transform_ForAnotherHeader_LeavesItUnchanged()
        {
            var other = Header("X-Correlation-Id");

            await TransformAsync(
                Operation(other),
                "/t/{slug}/api/v1/guest/orders");

            Assert.False(other.Required);
            Assert.Null(other.Description);
        }

        private static async Task TransformAsync(
            OpenApiOperation operation,
            string relativePath,
            string httpMethod = "POST")
        {
            var context = new OpenApiOperationTransformerContext
            {
                DocumentName = "v1",
                Description = new ApiDescription
                {
                    RelativePath = relativePath,
                    HttpMethod = httpMethod,
                },
                ApplicationServices = new EmptyServiceProvider(),
                Document = new OpenApiDocument(),
            };

            await new RequiredIdempotencyKeyHeaderTransformer()
                .TransformAsync(operation, context, CancellationToken.None);
        }

        private static OpenApiOperation Operation(params OpenApiParameter[] parameters) =>
            new() { Parameters = parameters };

        private static OpenApiParameter Header(string name) =>
            new() { Name = name, In = ParameterLocation.Header };

        private sealed class EmptyServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }
    }
}
