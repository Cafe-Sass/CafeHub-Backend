using System.Text.RegularExpressions;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class GuestDisplayNameRequestTransformer : IOpenApiSchemaTransformer, IOpenApiOperationTransformer
    {
        public const string GuestNameDescription =
            "Required. After trimming, must be 1 to 64 characters, with no control characters; the submitted value must not contain any digit (phone numbers are rejected).";

        public const string RefundGuestNameDescription =
            "Optional. Stored trimmed; blank or whitespace-only values are stored as null. No length, digit, or control-character validation is applied to this field on refund requests.";

        private const string PropertyName = "guestDisplayName";

        private static readonly HashSet<Type> OrderRequestTypes =
        [
            typeof(SubmitGuestOrderRequest),
            typeof(SubmitAssistedOrderRequest),
            typeof(SubmitWifiOrderRequest),
        ];

        private static readonly Dictionary<string, string> OperationDescriptions =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["/t/{slug}/api/v1/guest/orders"] = GuestNameDescription,
                ["/t/{slug}/api/v1/orders/assisted"] = GuestNameDescription,
                ["/t/{slug}/api/v1/guest/wifi/{code}/orders"] = GuestNameDescription,
                ["/t/{slug}/api/v1/guest/bills/{billReference}/refund-requests"] = RefundGuestNameDescription,
            };

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null)
            {
                return Task.CompletedTask;
            }

            var description = context.JsonTypeInfo.Type switch
            {
                var type when OrderRequestTypes.Contains(type) => GuestNameDescription,
                var type when type == typeof(SubmitGuestRefundRequestRequest) => RefundGuestNameDescription,
                _ => null,
            };

            if (description is not null)
            {
                SetDescription(schema, description);
            }

            return Task.CompletedTask;
        }

        public Task TransformAsync(
            OpenApiOperation operation,
            OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(operation);

            if (context?.Description is not { } description
                || !string.Equals(description.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
                || description.RelativePath is not { Length: > 0 } relativePath
                || !OperationDescriptions.TryGetValue(Normalize(relativePath), out var propertyDescription))
            {
                return Task.CompletedTask;
            }

            foreach (var content in operation.RequestBody?.Content?.Values ?? [])
            {
                if (content.Schema is OpenApiSchema schema)
                {
                    SetDescription(schema, propertyDescription);
                }
            }

            return Task.CompletedTask;
        }

        private static void SetDescription(OpenApiSchema schema, string description)
        {
            if (schema.Properties is not { } properties)
            {
                return;
            }

            var key = properties.Keys.SingleOrDefault(
                property => string.Equals(property, PropertyName, StringComparison.OrdinalIgnoreCase));
            if (key is not null && properties[key] is OpenApiSchema guestName)
            {
                guestName.Description = description;
            }
        }

        private static string Normalize(string relativePath) =>
            Regex.Replace(
                relativePath.StartsWith('/') ? relativePath : "/" + relativePath,
                @"\{([^}:]+):[^}]+\}",
                "{$1}");
    }
}
