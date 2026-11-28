using System.Reflection;
using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Queries;
using CafeHub.Application.Pagination;
using CafeHub.WebApi.Authentication;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Menu
{
    public sealed class TenantMenuImportsControllerTests
    {
        private static readonly Guid Id = Guid.NewGuid();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(nameof(TenantMenuImportsController.Create), "POST", null)]
        [InlineData(nameof(TenantMenuImportsController.List), "GET", null)]
        [InlineData(nameof(TenantMenuImportsController.Get), "GET", "{id:guid}")]
        [InlineData(nameof(TenantMenuImportsController.Extract), "POST", "{id:guid}/extract")]
        public void RoutesDeclareTheirMethodAndMenuImportPolicy(string action, string verb, string? template)
        {
            Assert.Equal(
                "t/{slug}/api/v1/menu/imports",
                typeof(TenantMenuImportsController).GetCustomAttribute<RouteAttribute>()!.Template);
            var method = typeof(TenantMenuImportsController).GetMethod(action)!;
            var route = Assert.Single(method.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>());
            Assert.Equal(verb, Assert.Single(route.HttpMethods));
            Assert.Equal(template, route.Template);
            var access = method.GetCustomAttribute<TenantAuthorizeAttribute>()!;
            Assert.Equal(TenantPermissions.MenuImport, access.Policy);
            Assert.Equal(TenantAuthenticationSchemes.Bearer, access.AuthenticationSchemes);
        }

        [Fact]
        public void Upload_ConsumesMultipartFormData()
        {
            var consumes = typeof(TenantMenuImportsController)
                .GetMethod(nameof(TenantMenuImportsController.Create))!
                .GetCustomAttribute<ConsumesAttribute>()!;

            Assert.Equal("multipart/form-data", Assert.Single(consumes.ContentTypes));
        }

        [Fact]
        public void MenuImportPermissionJoinsTheStaffCatalog()
        {
            Assert.Equal("menu.import", TenantPermissions.MenuImport);
            Assert.Contains(TenantPermissions.MenuImport, TenantPermissions.All);
            Assert.True(TenantPermissions.IsStaffGrant(TenantPermissions.MenuImport));
        }

        [Fact]
        public void ApiExplorer_DescribesTheRuntimeResponseTypesForAllThreeActions()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApplicationPart(typeof(TenantMenuImportsController).Assembly);
            using var provider = services.BuildServiceProvider();
            var actions = provider.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
                .ApiDescriptionGroups.Items.SelectMany(group => group.Items)
                .Where(description => description.ActionDescriptor is ControllerActionDescriptor action
                    && action.ControllerTypeInfo.AsType() == typeof(TenantMenuImportsController))
                .ToDictionary(description => ((ControllerActionDescriptor)description.ActionDescriptor).ActionName);

            Assert.Equal(4, actions.Count);
            Verify(nameof(TenantMenuImportsController.Create), typeof(MenuImportSessionResponse), 201, 400, 401, 403, 404);
            Verify(nameof(TenantMenuImportsController.List), typeof(OffsetPage<MenuImportSessionResponse>), 200, 400, 401, 403, 404);
            Verify(nameof(TenantMenuImportsController.Get), typeof(MenuImportSessionResponse), 200, 400, 401, 403, 404);
            Verify(nameof(TenantMenuImportsController.Extract), typeof(MenuImportSessionResponse), 200, 400, 401, 403, 404, 409);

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
        public async Task Create_StoresTheStreamAndReturnsTheSessionLocation()
        {
            var sender = new RecordingSender { Response = Result.Success(Session()) };
            var controller = CreateController(sender);
            using var stream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);
            var file = new FormFile(stream, 0, stream.Length, "file", "menu.jpg");

            var response = await controller.Create("fixture-cafe", new CreateMenuImportRequest(file), default);

            var created = Assert.IsType<CreatedAtActionResult>(response.Result);
            Assert.Equal(nameof(TenantMenuImportsController.Get), created.ActionName);
            Assert.Equal(Id, created.RouteValues!["id"]);
            Assert.Equal("fixture-cafe", created.RouteValues["slug"]);
            var command = Assert.IsType<CreateMenuImportSessionCommand>(sender.LastRequest);
            Assert.NotNull(command.Content);
        }

        [Fact]
        public async Task List_ForwardsThePagingRequest()
        {
            var sender = new RecordingSender
            {
                Response = Result.Success(OffsetPage<MenuImportSessionResponse>.Create([], 2, 10, null)),
            };
            var controller = CreateController(sender);
            var paging = new OffsetPageRequest { Page = 2, PageSize = 10 };

            var response = await controller.List(paging, default);

            Assert.IsType<OkObjectResult>(response.Result);
            var query = Assert.IsType<ListMenuImportSessionsQuery>(sender.LastRequest);
            Assert.Equal(paging, query.Paging);
        }

        [Fact]
        public async Task Get_ReturnsNotFoundWhenTheCafeHasNoSuchSession()
        {
            var sender = new RecordingSender { Response = Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotFound()) };
            var controller = CreateController(sender);

            var response = await controller.Get(Id, default);

            Assert.Equal(404, Assert.IsType<ObjectResult>(response.Result).StatusCode);
            Assert.Equal(new GetMenuImportSessionQuery(Id), Assert.IsType<GetMenuImportSessionQuery>(sender.LastRequest));
        }

        [Fact]
        public async Task Extract_DispatchesTheSessionCommand()
        {
            var sender = new RecordingSender { Response = Result.Success(Session()) };
            var controller = CreateController(sender);

            var response = await controller.Extract(Id, default);

            Assert.IsType<OkObjectResult>(response.Result);
            Assert.Equal(new ExtractMenuImportCommand(Id), Assert.IsType<ExtractMenuImportCommand>(sender.LastRequest));
        }

        private static MenuImportSessionResponse Session() => new(
            Id, "Uploaded", null, Guid.NewGuid(), null, null, 0, 0, Now, Now);

        private static TenantMenuImportsController CreateController(RecordingSender sender) =>
            new(sender, new CorrelationStub()) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };

        private sealed class CorrelationStub : ICorrelationIdAccessor
        {
            public string? CorrelationId => null;
        }
    }
}
