using System.Text.RegularExpressions;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    /// <summary>
    /// Marks the Idempotency-Key header required for the POST endpoints whose command validators
    /// reject a missing or malformed key and adds the accepted format. It changes only the document;
    /// binding, validation, routes, and authorization are untouched.
    /// </summary>
    public sealed class RequiredIdempotencyKeyHeaderTransformer : IOpenApiOperationTransformer
    {
        private const string HeaderName = "Idempotency-Key";

        private const string Description =
            "Required. 8 to 64 characters using only ASCII letters, digits, hyphen, or underscore.";

        private static readonly HashSet<string> RequiredPaths = new(StringComparer.OrdinalIgnoreCase)
        {
            "/t/{slug}/api/v1/bills/{billId}/payments/cash",
            "/t/{slug}/api/v1/branches/{branchId}/inventory/movements",
            "/t/{slug}/api/v1/guest/bills/{billReference}/refund-requests",
            "/t/{slug}/api/v1/guest/bills/{billReference}/payment-proofs",
            "/t/{slug}/api/v1/guest/orders",
            "/t/{slug}/api/v1/guest/wifi/{code}/orders",
            "/t/{slug}/api/v1/inventory/branches/{branchId}/batches",
            "/t/{slug}/api/v1/menu/imports/{id}/apply",
            "/t/{slug}/api/v1/orders/assisted",
            "/api/v1/onboarding/requests/{id}/payments",
        };

        public Task TransformAsync(
            OpenApiOperation operation,
            OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(operation);

            if (context?.Description is not { } description
                || !string.Equals(description.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
                || description.RelativePath is not { Length: > 0 } relativePath
                || !RequiredPaths.Contains(Normalize(relativePath)))
            {
                return Task.CompletedTask;
            }

            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is OpenApiParameter documented
                    && parameter.In == ParameterLocation.Header
                    && string.Equals(parameter.Name, HeaderName, StringComparison.OrdinalIgnoreCase))
                {
                    documented.Required = true;
                    documented.Description = Description;
                }
            }

            return Task.CompletedTask;
        }

        private static string Normalize(string relativePath) =>
            Regex.Replace(
                relativePath.StartsWith('/') ? relativePath : "/" + relativePath,
                @"\{([^}:]+):[^}]+\}",
                "{$1}");
    }
}
