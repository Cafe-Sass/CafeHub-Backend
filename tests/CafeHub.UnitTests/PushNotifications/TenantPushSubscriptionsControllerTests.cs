using System.Reflection;
using CafeHub.Application.Identity;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class TenantPushSubscriptionsControllerTests
    {
        [Fact]
        public void GetVapidKeyIsAnAuthenticatedTenantUserGetAction()
        {
            var action = typeof(TenantPushSubscriptionsController).GetMethod(nameof(TenantPushSubscriptionsController.GetVapidKey))!;

            Assert.NotNull(action.GetCustomAttribute<HttpGetAttribute>());
            Assert.Equal("vapid-key", action.GetCustomAttribute<HttpGetAttribute>()!.Template);
            Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
            var authorize = Assert.IsType<TenantAuthorizeAttribute>(action.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(TenantPolicies.TenantUser, authorize.Policy);
        }

        [Fact]
        public void SubscribeIsAnOrdersViewPostAction()
        {
            var action = typeof(TenantPushSubscriptionsController).GetMethod(nameof(TenantPushSubscriptionsController.Subscribe))!;

            Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
            Assert.Null(action.GetCustomAttribute<HttpPostAttribute>()!.Template);
            Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
            var authorize = Assert.IsType<TenantAuthorizeAttribute>(action.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(TenantPermissions.OrdersView, authorize.Policy);
        }

        [Fact]
        public void UnsubscribeIsAnAuthenticatedOwnSubscriptionDeleteAction()
        {
            var action = typeof(TenantPushSubscriptionsController).GetMethod(nameof(TenantPushSubscriptionsController.Unsubscribe))!;

            Assert.Equal("{id:guid}", action.GetCustomAttribute<HttpDeleteAttribute>()!.Template);
            Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
            var authorize = Assert.IsType<TenantAuthorizeAttribute>(action.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(TenantPolicies.TenantUser, authorize.Policy);
        }

        [Fact]
        public void TheControllerUsesTheMePushSubscriptionsRoute()
        {
            Assert.Equal(
                "t/{slug}/api/v1/me/push-subscriptions",
                typeof(TenantPushSubscriptionsController).GetCustomAttribute<RouteAttribute>()!.Template);
        }
    }
}
