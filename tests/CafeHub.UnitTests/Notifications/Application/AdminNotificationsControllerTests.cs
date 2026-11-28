using System.Reflection;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Notifications;
using CafeHub.Application.Notifications.Queries;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class AdminNotificationsControllerTests
    {
        [Fact]
        public void Controller_IsAnApiControllerOnTheAdminNotificationsRoute()
        {
            var controller = typeof(AdminNotificationsController);

            Assert.NotEmpty(controller.GetCustomAttributes<ApiControllerAttribute>());
            var route = Assert.Single(controller.GetCustomAttributes<RouteAttribute>());
            Assert.Equal("api/v1/admin/notifications", route.Template);
        }

        [Fact]
        public void List_IsAGetProtectedByTheSuperAdminPolicy()
        {
            var method = typeof(AdminNotificationsController)
                .GetMethod(nameof(AdminNotificationsController.List));

            Assert.NotNull(method);
            Assert.NotEmpty(method.GetCustomAttributes<HttpGetAttribute>());
            var authorize = Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>());
            Assert.Equal(PlatformAuthorizationPolicies.SuperAdmin, authorize.Policy);
        }

        [Fact]
        public async Task List_SendsTheQueryAndReturnsThePage()
        {
            var page = OffsetPage<NotificationAttemptListItem>.Create(
                new[]
                {
                    new NotificationAttemptListItem(
                        Guid.CreateVersion7(),
                        "TenantReady",
                        Guid.CreateVersion7(),
                        "TenantReady:subject",
                        NotificationAttemptState.Abandoned,
                        3,
                        NotificationErrors.SendFailedCode,
                        null,
                        null,
                        DateTimeOffset.UnixEpoch,
                        DateTimeOffset.UnixEpoch),
                },
                page: 1,
                pageSize: 20,
                totalCount: null);

            var sender = new RecordingSender { Response = Result.Success(page) };
            var controller = new AdminNotificationsController(sender);
            var query = new ListNotificationAttemptsQuery { State = NotificationAttemptState.Abandoned };

            var action = await controller.List(query, CancellationToken.None);

            var ok = Assert.IsType<OkObjectResult>(action.Result);
            Assert.Same(page, ok.Value);
            Assert.Equal(1, sender.CallCount);
            Assert.Same(query, sender.LastRequest);
        }
    }
}
