using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests
{
    public sealed class RouteVersioningCoverageTests
    {
        private static readonly string[] SupportedVersions = ["v1"];

        [Fact]
        public void EveryControllerAction_EffectiveRouteTemplate_IsUnderASupportedVersion()
        {
            var actions = CollectActionRoutes();

            Assert.NotEmpty(actions);
            var problems = actions
                .Select(action => (
                    action.Controller,
                    action.Action,
                    action.Template,
                    Problem: FindVersionProblem(action.Template)))
                .Where(item => item.Problem is not null)
                .Select(item => $"{item.Controller}.{item.Action} '{item.Template}': {item.Problem}")
                .ToArray();

            Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));
        }

        [Fact]
        public void TheVersioningGuard_RejectsUnversionedAndUnknownVersions_AndAcceptsVersionedFamilies()
        {
            Assert.Null(FindVersionProblem("api/v1"));
            Assert.Null(FindVersionProblem("api/v1/admin/auth"));
            Assert.Null(FindVersionProblem("/api/v1/admin/auth"));
            Assert.Null(FindVersionProblem("~/t/{slug}/api/v1/orders"));
            Assert.Null(FindVersionProblem("t/{slug}/api/v1"));

            Assert.NotNull(FindVersionProblem(null));
            Assert.NotNull(FindVersionProblem(string.Empty));
            Assert.NotNull(FindVersionProblem("api/v2/admin/auth"));
            Assert.NotNull(FindVersionProblem("t/{slug}/api/v2/orders"));
            Assert.NotNull(FindVersionProblem("/health/live"));
            Assert.NotNull(FindVersionProblem("t/{slug}/hubs/orders"));
            Assert.NotNull(FindVersionProblem("t/other/api/v1/orders"));
        }

        private static string? FindVersionProblem(string? template)
        {
            if (string.IsNullOrWhiteSpace(template))
            {
                return "has no attribute route template.";
            }

            var normalized = template.TrimStart('~', '/');
            if (!IsUnderFamily(normalized, "api") && !IsUnderFamily(normalized, "t/{slug}/api"))
            {
                return "must be under a supported version of api/{version} or t/{slug}/api/{version}.";
            }

            return null;
        }

        private static bool IsUnderFamily(string template, string familyPrefix)
        {
            foreach (var version in SupportedVersions)
            {
                var prefix = $"{familyPrefix}/{version}";
                if (template.Equals(prefix, StringComparison.Ordinal)
                    || template.StartsWith(prefix + "/", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static ActionRoute[] CollectActionRoutes()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApplicationPart(typeof(TenantAuthController).Assembly);
            using var provider = services.BuildServiceProvider();

            return provider.GetRequiredService<IActionDescriptorCollectionProvider>()
                .ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                // AttributeRouteInfo.Template is the effective controller + action template, including absolute routes.
                .Select(action => new ActionRoute(
                    action.ControllerName,
                    action.ActionName,
                    action.AttributeRouteInfo?.Template))
                .ToArray();
        }

        private sealed record ActionRoute(string Controller, string Action, string? Template);
    }
}
