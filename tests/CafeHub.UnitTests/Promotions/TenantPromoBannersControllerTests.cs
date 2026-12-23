using System.Reflection;
using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.Commands;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Promotions.Queries;
using CafeHub.WebApi.Authentication;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class TenantPromoBannersControllerTests
    {
        private static readonly Guid Id = Guid.NewGuid();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(nameof(TenantPromoBannersController.List), "GET", null)]
        [InlineData(nameof(TenantPromoBannersController.Get), "GET", "{id:guid}")]
        [InlineData(nameof(TenantPromoBannersController.Create), "POST", null)]
        [InlineData(nameof(TenantPromoBannersController.Update), "PUT", "{id:guid}")]
        [InlineData(nameof(TenantPromoBannersController.Reorder), "PUT", "order")]
        [InlineData(nameof(TenantPromoBannersController.Deactivate), "POST", "{id:guid}/deactivate")]
        [InlineData(nameof(TenantPromoBannersController.Reactivate), "POST", "{id:guid}/reactivate")]
        public void RoutesDeclareTheirMethodAndPromotionsPolicy(string action, string verb, string? template)
        {
            Assert.Equal(
                "t/{slug}/api/v1/promotions/banners",
                typeof(TenantPromoBannersController).GetCustomAttribute<RouteAttribute>()!.Template);
            var method = typeof(TenantPromoBannersController).GetMethod(action)!;
            var route = Assert.Single(method.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>());
            Assert.Equal(verb, Assert.Single(route.HttpMethods));
            Assert.Equal(template, route.Template);
            var access = method.GetCustomAttribute<TenantAuthorizeAttribute>()!;
            Assert.Equal(TenantPermissions.CafePromotionsManage, access.Policy);
            Assert.Equal(TenantAuthenticationSchemes.Bearer, access.AuthenticationSchemes);
        }

        [Fact]
        public void Create_ConsumesMultipartFormData()
        {
            var consumes = typeof(TenantPromoBannersController)
                .GetMethod(nameof(TenantPromoBannersController.Create))!
                .GetCustomAttribute<ConsumesAttribute>()!;

            Assert.Equal("multipart/form-data", Assert.Single(consumes.ContentTypes));
        }

        [Fact]
        public void PromotionsPermissionJoinsTheStaffCatalog()
        {
            Assert.Equal("promotions.manage", TenantPermissions.PromotionsManage);
            Assert.Contains(TenantPermissions.PromotionsManage, TenantPermissions.All);
            Assert.True(TenantPermissions.IsStaffGrant(TenantPermissions.PromotionsManage));
        }

        [Fact]
        public void ApiExplorer_DescribesAllSevenActions()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApplicationPart(typeof(TenantPromoBannersController).Assembly);
            using var provider = services.BuildServiceProvider();
            var actions = provider.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
                .ApiDescriptionGroups.Items.SelectMany(group => group.Items)
                .Where(description => description.ActionDescriptor is ControllerActionDescriptor action
                    && action.ControllerTypeInfo.AsType() == typeof(TenantPromoBannersController))
                .ToDictionary(description => ((ControllerActionDescriptor)description.ActionDescriptor).ActionName);

            Assert.Equal(7, actions.Count);
            Verify(nameof(TenantPromoBannersController.List), typeof(OffsetPage<PromoBannerResponse>), 200, 400, 401, 403, 404);
            Verify(nameof(TenantPromoBannersController.Get), typeof(PromoBannerResponse), 200, 400, 401, 403, 404);
            Verify(nameof(TenantPromoBannersController.Create), typeof(PromoBannerResponse), 201, 400, 401, 403, 404, 409);
            Verify(nameof(TenantPromoBannersController.Update), typeof(PromoBannerResponse), 200, 400, 401, 403, 404, 409);
            Verify(nameof(TenantPromoBannersController.Reorder), typeof(IReadOnlyList<PromoBannerResponse>), 200, 400, 401, 403, 404, 409);
            Verify(nameof(TenantPromoBannersController.Deactivate), typeof(PromoBannerResponse), 200, 400, 401, 403, 404, 409);
            Verify(nameof(TenantPromoBannersController.Reactivate), typeof(PromoBannerResponse), 200, 400, 401, 403, 404, 409);

            void Verify(string action, Type successType, params int[] codes)
            {
                var responses = actions[action].SupportedResponseTypes.OrderBy(response => response.StatusCode).ToArray();
                Assert.Equal(codes, responses.Select(response => response.StatusCode));
                Assert.Equal(successType, responses[0].Type);
                Assert.Equal("application/json", Assert.Single(responses[0].ApiResponseFormats).MediaType);
                Assert.All(responses.Skip(1), response =>
                {
                    Assert.Equal(response.StatusCode == 400 ? typeof(ValidationProblemDetails) : typeof(ProblemDetails), response.Type);
                    Assert.Contains(response.ApiResponseFormats, format => format.MediaType == "application/problem+json");
                });
            }
        }

        [Fact]
        public async Task Create_StoresTheImageAndReturnsTheLocation()
        {
            var sender = new RecordingSender { Response = Result.Success(Banner()) };
            var controller = CreateController(sender);
            using var stream = new MemoryStream([0x89, 0x50, 0x4E, 0x47]);
            var file = new FormFile(stream, 0, stream.Length, "image", "banner.png");
            var request = new CreatePromoBannerRequest("Offer", "Half price", Now, Now.AddDays(1), 2, file);

            var response = await controller.Create("fixture-cafe", request, default);

            var created = Assert.IsType<CreatedAtActionResult>(response.Result);
            Assert.Equal(nameof(TenantPromoBannersController.Get), created.ActionName);
            Assert.Equal("fixture-cafe", created.RouteValues!["slug"]);
            var command = Assert.IsType<CreatePromoBannerCommand>(sender.LastRequest);
            Assert.NotNull(command.Image);
            Assert.Equal("Offer", command.Title);
            Assert.Equal(2, command.SortOrder);
        }

        [Fact]
        public async Task ManagementActions_DispatchTheirCommands()
        {
            var sender = new RecordingSender { Response = Result.Success(Banner()) };
            var controller = CreateController(sender);

            await controller.Update(Id, new UpdatePromoBannerRequest("Offer", "Half price", null, null, "3"), default);
            var update = Assert.IsType<UpdatePromoBannerCommand>(sender.LastRequest);
            Assert.Equal(Id, update.Id);

            sender.Response = Result.Success<IReadOnlyList<PromoBannerResponse>>([Banner()]);
            await controller.Reorder(new ReorderPromoBannersRequest([Id]), default);
            var reorder = Assert.IsType<ReorderPromoBannersCommand>(sender.LastRequest);
            Assert.Equal([Id], reorder.OrderedIds);

            sender.Response = Result.Success(Banner());
            await controller.Deactivate(Id, new PromoBannerLifecycleRequest("4"), default);
            var deactivate = Assert.IsType<DeactivatePromoBannerCommand>(sender.LastRequest);
            Assert.Equal("4", deactivate.ConcurrencyToken);

            await controller.Reactivate(Id, new PromoBannerLifecycleRequest("5"), default);
            Assert.IsType<ReactivatePromoBannerCommand>(sender.LastRequest);
        }

        private static PromoBannerResponse Banner() => new(
            Id, "Offer", "Half price", "tenants/a/image", null, null, 0, "Active", "1");

        private static TenantPromoBannersController CreateController(RecordingSender sender) =>
            new(sender, new CorrelationStub()) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };

        private sealed class CorrelationStub : ICorrelationIdAccessor
        {
            public string? CorrelationId => null;
        }
    }
}
