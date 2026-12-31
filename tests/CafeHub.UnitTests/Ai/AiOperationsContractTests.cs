using System.Reflection;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.Ai
{
    public sealed class AiOperationsContractTests
    {
        [Theory]
        [InlineData(typeof(TenantAiInventoryStockController), "t/{slug}/api/v1/ai/inventory/stock", "branch_id,page,pageSize")]
        [InlineData(typeof(TenantAiInventoryMovementsController), "t/{slug}/api/v1/ai/inventory/movements", "from,to,branch_id,page,pageSize")]
        [InlineData(typeof(TenantAiStaffAttendanceController), "t/{slug}/api/v1/ai/staff/attendance", "date,branch_id,page,pageSize")]
        public void OperationEndpointsUseTheAiKeyFilterAllowedParametersAndNoCookieAuth(
            Type controller,
            string route,
            string allowedParameters)
        {
            Assert.Equal(route, controller.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(controller.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Null(controller.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(
                typeof(AiServiceKeyAuthorizationFilter),
                Assert.IsType<ServiceFilterAttribute>(controller.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var action = controller.GetMethod(nameof(TenantAiInventoryStockController.List))!;
            var allowed = Assert.Single(action.GetCustomAttributes<AllowedQueryParametersAttribute>());
            var names = Assert.IsType<HashSet<string>>(
                typeof(AllowedQueryParametersAttribute)
                    .GetField("allowed", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(allowed));
            Assert.Equal(
                allowedParameters.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase),
                names);
            var queryNames = action.GetParameters()
                .Select(parameter => parameter.GetCustomAttribute<FromQueryAttribute>())
                .Where(attribute => attribute is not null)
                .Select(attribute => attribute!.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(
                allowedParameters.Split(',').OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                queryNames);
        }
    }
}
