using CafeHub.WebApi.Documentation;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.UnitTests.Documentation
{
    public sealed class RequiredQueryParameterTransformerTests
    {
        private const string BranchDescription =
            "Required for owner tokens; staff tokens use their assigned branch.";

        [Fact]
        public async Task Transform_ForAListedPath_MarksTheQueryParameterRequired()
        {
            var parameter = Query("branchId");

            await TransformAsync(
                Operation(parameter),
                "/t/{slug}/api/v1/bills");

            Assert.True(parameter.Required);
            Assert.Equal(BranchDescription, parameter.Description);
        }

        [Fact]
        public async Task Transform_ForAnUnlistedPath_LeavesTheParameterUnchanged()
        {
            var parameter = Query("branchId");

            await TransformAsync(
                Operation(parameter),
                "/t/{slug}/api/v1/branches");

            Assert.False(parameter.Required);
            Assert.Null(parameter.Description);
        }

        [Fact]
        public async Task Transform_ForDashboard_RequiresDatesButLeavesBranchOptional()
        {
            var branchId = Query("branchId");
            var from = Query("from");
            var to = Query("to");

            await TransformAsync(
                Operation(branchId, from, to),
                "/t/{slug}/api/v1/dashboard");

            Assert.False(branchId.Required);
            Assert.Null(branchId.Description);
            Assert.True(from.Required);
            Assert.True(to.Required);
            Assert.Contains("cafe time zone", from.Description, StringComparison.Ordinal);
            Assert.Equal(from.Description, to.Description);
        }

        [Fact]
        public async Task Transform_MatchesParameterNamesCaseInsensitively()
        {
            var parameter = Query("BranchId");

            await TransformAsync(
                Operation(parameter),
                "/t/{slug}/api/v1/orders");

            Assert.True(parameter.Required);
        }

        [Fact]
        public async Task Transform_ForANonGetOperation_LeavesTheParameterUnchanged()
        {
            var parameter = Query("branchId");

            await TransformAsync(
                Operation(parameter),
                "/t/{slug}/api/v1/bills",
                "POST");

            Assert.False(parameter.Required);
            Assert.Null(parameter.Description);
        }

        [Fact]
        public async Task Transform_ForAttendance_AddsTheUtcInclusiveRangeNotes()
        {
            var branchId = Query("branchId");
            var from = Query("from");
            var to = Query("to");

            await TransformAsync(
                Operation(branchId, from, to),
                "/t/{slug}/api/v1/attendance");

            Assert.True(branchId.Required);
            Assert.False(from.Required);
            Assert.False(to.Required);
            Assert.Contains("UTC midnight", from.Description, StringComparison.Ordinal);
            Assert.Contains("inclusive", to.Description, StringComparison.Ordinal);
        }

        private static async Task TransformAsync(
            OpenApiOperation operation,
            string relativePath,
            string httpMethod = "GET")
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

            await new RequiredQueryParameterTransformer()
                .TransformAsync(operation, context, CancellationToken.None);
        }

        private static OpenApiOperation Operation(params OpenApiParameter[] parameters) =>
            new() { Parameters = parameters };

        private static OpenApiParameter Query(string name) =>
            new() { Name = name, In = ParameterLocation.Query };

        private sealed class EmptyServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }
    }
}
