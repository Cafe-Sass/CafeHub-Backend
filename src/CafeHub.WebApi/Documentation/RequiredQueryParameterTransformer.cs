using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    /// <summary>
    /// Marks query parameters that handlers reject when missing as required in the generated OpenAPI
    /// document and adds contract notes for date ranges. It changes only the document; model binding,
    /// validation, routes, and authorization are untouched.
    /// </summary>
    public sealed class RequiredQueryParameterTransformer : IOpenApiOperationTransformer
    {
        private const string OwnerBranchDescription =
            "Required for owner tokens; staff tokens use their assigned branch.";

        private const string DashboardRangeDescription =
            "ISO date YYYY-MM-DD, interpreted in the cafe time zone, `to` is exclusive and must be after `from`, max range 366 days";

        private const string UtcInclusiveRangeDescription =
            "ISO date YYYY-MM-DD, interpreted as UTC midnight; `from` is inclusive and `to` is inclusive (the whole day is included).";

        private static readonly DocumentedParameter BranchRequired =
            new(Required: true, OwnerBranchDescription);

        private static readonly DocumentedParameter DashboardRange =
            new(Required: true, DashboardRangeDescription);

        private static readonly DocumentedParameter UtcInclusiveRange =
            new(Required: null, UtcInclusiveRangeDescription);

        private static readonly Dictionary<string, Dictionary<string, DocumentedParameter>> Rules =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["/t/{slug}/api/v1/bills"] = BranchOnly(),
                ["/t/{slug}/api/v1/payments"] = BranchOnly(),
                ["/t/{slug}/api/v1/orders"] = BranchOnly(),
                ["/t/{slug}/api/v1/guest-mutes"] = BranchOnly(),
                ["/t/{slug}/api/v1/attendance"] = BranchWithUtcRange(),
                ["/t/{slug}/api/v1/attendance/unmatched"] = BranchOnly(),
                ["/t/{slug}/api/v1/attendance/devices"] = BranchOnly(),
                ["/t/{slug}/api/v1/orders/missed-summary"] = BranchWithUtcRange(),
                ["/t/{slug}/api/v1/guest-mutes/summary"] = BranchWithUtcRange(),
                ["/t/{slug}/api/v1/dashboard"] = DashboardRanges(),
                ["/t/{slug}/api/v1/dashboard/leakage"] = DashboardRanges(),
                ["/t/{slug}/api/v1/dashboard/{metric}"] = DashboardRanges(),
                ["/t/{slug}/api/v1/insights"] = DashboardRanges(),
            };

        public Task TransformAsync(
            OpenApiOperation operation,
            OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(operation);

            if (context?.Description is not { } description
                || !string.Equals(description.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)
                || description.RelativePath is not { Length: > 0 } relativePath
                || !Rules.TryGetValue(Normalize(relativePath), out var parameters))
            {
                return Task.CompletedTask;
            }

            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is not OpenApiParameter documented
                    || parameter.In != ParameterLocation.Query
                    || parameter.Name is not { } name
                    || !parameters.TryGetValue(name, out var rule))
                {
                    continue;
                }

                if (rule.Required is { } required)
                {
                    documented.Required = required;
                }

                if (rule.Description is { } descriptionText)
                {
                    documented.Description = descriptionText;
                }
            }

            return Task.CompletedTask;
        }

        private static string Normalize(string relativePath) =>
            relativePath.StartsWith('/') ? relativePath : "/" + relativePath;

        private static Dictionary<string, DocumentedParameter> BranchOnly() =>
            new(StringComparer.OrdinalIgnoreCase) { ["branchId"] = BranchRequired };

        private static Dictionary<string, DocumentedParameter> BranchWithUtcRange() =>
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["branchId"] = BranchRequired,
                ["from"] = UtcInclusiveRange,
                ["to"] = UtcInclusiveRange,
            };

        private static Dictionary<string, DocumentedParameter> DashboardRanges() =>
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["from"] = DashboardRange,
                ["to"] = DashboardRange,
            };

        private sealed record DocumentedParameter(bool? Required, string? Description);
    }
}
