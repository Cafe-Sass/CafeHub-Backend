using System.Text.RegularExpressions;
using CafeHub.Application.Media;
using CafeHub.Infrastructure.Media;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    public sealed class UploadLimitsOperationTransformer : IOpenApiOperationTransformer
    {
        private static readonly Dictionary<(string Method, string Path), (string Property, MediaPurpose Purpose)> Uploads = new()
        {
            [("PUT", "/t/{slug}/api/v1/cafe-profile/logo")] = ("file", MediaPurpose.BrandingImage),
            [("POST", "/t/{slug}/api/v1/promotions/banners")] = ("image", MediaPurpose.BrandingImage),
            [("POST", "/t/{slug}/api/v1/guest/bills/{billReference}/payment-proofs")] = ("image", MediaPurpose.PaymentProof),
            [("POST", "/t/{slug}/api/v1/guest/bills/{billReference}/refund-requests")] = ("evidence", MediaPurpose.RefundEvidence),
            [("POST", "/t/{slug}/api/v1/menu/imports")] = ("file", MediaPurpose.MenuImport),
        };

        public Task TransformAsync(
            OpenApiOperation operation,
            OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(operation);

            if (context?.Description is not { } description
                || description.HttpMethod is not { Length: > 0 } method
                || description.RelativePath is not { Length: > 0 } relativePath
                || !Uploads.TryGetValue((method.ToUpperInvariant(), Normalize(relativePath)), out var upload))
            {
                return Task.CompletedTask;
            }

            var options = context.ApplicationServices?.GetService<MediaOptions>();
            var maxBytes = options?.MaxBytes ?? MediaUploadLimits.MaxFileBytes;
            var descriptionText = MediaUploadLimits.Describe(upload.Purpose, maxBytes);

            foreach (var content in operation.RequestBody?.Content?.Values ?? [])
            {
                if (content.Schema is not OpenApiSchema { Properties: { } properties })
                {
                    continue;
                }

                var matchingKey = properties
                    .Where(property => string.Equals(property.Key, upload.Property, StringComparison.OrdinalIgnoreCase)
                        && property.Value is not null)
                    .Select(property => property.Key)
                    .FirstOrDefault();

                if (matchingKey is not null)
                {
                    properties[matchingKey] = new OpenApiSchema
                    {
                        Description = descriptionText,
                        AllOf = [properties[matchingKey]],
                    };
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
