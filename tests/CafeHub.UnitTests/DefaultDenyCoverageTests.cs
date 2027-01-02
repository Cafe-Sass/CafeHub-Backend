using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests
{
    public sealed class DefaultDenyCoverageTests
    {
        private static readonly string[] ExpectedAnonymousAllowList =
        [
            "AdminAuth.Login",
            "AdminAuth.Logout",
            "AdminAuth.Refresh",
            "OnboardingRequests.GetStatus",
            "OnboardingRequests.Pay",
            "OnboardingRequests.Post",
            "TenantAiBranches.List",
            "TenantAiInsights.Ingest",
            "TenantAiInventoryMovements.List",
            "TenantAiInventoryStock.List",
            "TenantAiMenu.List",
            "TenantAiOrders.List",
            "TenantAiPaymentExceptions.List",
            "TenantAiSalesItems.List",
            "TenantAiSalesSummary.Get",
            "TenantAiStaffAttendance.List",
            "TenantAiWifiSummary.Get",
            "TenantAttendanceConnector.Events",
            "TenantAuth.Login",
            "TenantAuth.Logout",
            "TenantAuth.Refresh",
            "TenantGuestBills.GetConfirmedPayments",
            "TenantGuestBills.SubmitProof",
            "TenantGuestBills.SubmitRefundRequest",
            "TenantGuestMedia.Get",
            "TenantGuestOrders.Status",
            "TenantGuestOrders.Submit",
            "TenantGuestQr.Banners",
            "TenantGuestQr.Discovery",
            "TenantGuestQr.Menu",
            "TenantGuestQr.PaymentOptions",
            "TenantGuestQr.Resolve",
            "TenantGuestReceipts.Get",
            "TenantGuestRefundRequests.Get",
            "TenantGuestWifi.Get",
            "TenantGuestWifi.SubmitOrder",
            "TenantPrintConnector.Claim",
            "TenantPrintConnector.Failed",
            "TenantPrintConnector.Succeeded",
            "TenantSignedMediaUploads.Put",
        ];

        [Fact]
        public void EveryControllerAction_IsExplicitlyAuthorizedOrAllowListed()
        {
            var actions = CollectActionFacts();

            Assert.NotEmpty(actions);
            var missingPolicy = actions
                .Where(action => FindMissingPolicy(action) is not null)
                .Select(action => $"{action.Controller}.{action.Action} {action.Template}")
                .ToArray();
            Assert.True(missingPolicy.Length == 0, string.Join(Environment.NewLine, missingPolicy));

            var anonymous = actions
                .Where(action => action.Anonymous)
                .Select(action => $"{action.Controller}.{action.Action}")
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(ExpectedAnonymousAllowList.OrderBy(name => name, StringComparer.Ordinal), anonymous);

            var connectors = actions
                .Where(action => action.Controller is "TenantPrintConnector" or "TenantAttendanceConnector")
                .ToArray();
            Assert.NotEmpty(connectors);
            Assert.All(connectors, action => Assert.True(
                action.KeyFiltered,
                $"{action.Controller}.{action.Action} is not protected by a connector key filter."));
        }

        [Fact]
        public void TheDefaultDenyCheckReportsAnUnprotectedAction()
        {
            var unprotected = new ActionFacts(
                "FakeController", "Leak", "api/v1/fake", Authorized: false, Anonymous: false, KeyFiltered: false);
            var authorized = new ActionFacts(
                "FakeController", "Read", "api/v1/fake", Authorized: true, Anonymous: false, KeyFiltered: false);
            var connector = new ActionFacts(
                "FakeConnector", "Claim", "t/{slug}/api/v1/connector/fake/claim",
                Authorized: false, Anonymous: true, KeyFiltered: true);
            var anonymous = new ActionFacts(
                "FakeGuest", "Resolve", "t/{slug}/api/v1/guest/fake", Authorized: false, Anonymous: true, KeyFiltered: false);

            Assert.NotNull(FindMissingPolicy(unprotected));
            Assert.Null(FindMissingPolicy(authorized));
            Assert.Null(FindMissingPolicy(connector));
            Assert.Null(FindMissingPolicy(anonymous));
            Assert.DoesNotContain("FakeGuest.Resolve", ExpectedAnonymousAllowList);
        }

        private static string? FindMissingPolicy(ActionFacts action)
        {
            if (action.Authorized || action.KeyFiltered)
            {
                return null;
            }

            return action.Anonymous
                ? null
                : $"{action.Controller}.{action.Action} has no authorization metadata.";
        }

        private static ActionFacts[] CollectActionFacts()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApplicationPart(typeof(TenantAuthController).Assembly);
            using var provider = services.BuildServiceProvider();

            return provider.GetRequiredService<IActionDescriptorCollectionProvider>()
                .ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                .Select(action => new ActionFacts(
                    action.ControllerName,
                    action.ActionName,
                    action.AttributeRouteInfo?.Template ?? string.Empty,
                    Authorized: action.EndpointMetadata.OfType<IAuthorizeData>().Any(),
                    Anonymous: action.EndpointMetadata.OfType<IAllowAnonymous>().Any(),
                    KeyFiltered: action.FilterDescriptors.Any(
                        descriptor => descriptor.Filter is ServiceFilterAttribute)))
                .ToArray();
        }

        private sealed record ActionFacts(
            string Controller,
            string Action,
            string Template,
            bool Authorized,
            bool Anonymous,
            bool KeyFiltered);
    }
}
