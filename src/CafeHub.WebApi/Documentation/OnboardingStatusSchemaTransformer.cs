using System.Text.Json.Nodes;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.DTOs;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    /// <summary>
    /// Documents the separate public status vocabulary returned by GET
    /// /api/v1/onboarding/requests/{id}/status and marks its terminal values.
    /// </summary>
    public sealed class OnboardingStatusSchemaTransformer : IOpenApiSchemaTransformer
    {
        public const string StatusDescription =
            "Public onboarding status. Values: registered (registration submitted, awaiting payment), " +
            "awaiting_review (payment received, waiting for review), approved (reserved in the vocabulary; " +
            "the current status mapper does not return it), provisioning (tenant provisioning in progress), " +
            "ready (tenant is active, suspended, or terminated), rejected (request rejected), " +
            "failed (payment failed, request cancelled, or provisioning failed). " +
            "Terminal values: ready, rejected, failed.";

        private static readonly string[] Values =
        [
            OnboardingStatusValues.Registered,
            OnboardingStatusValues.AwaitingReview,
            OnboardingStatusValues.Approved,
            OnboardingStatusValues.Provisioning,
            OnboardingStatusValues.Ready,
            OnboardingStatusValues.Rejected,
            OnboardingStatusValues.Failed,
        ];

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null || context.JsonTypeInfo.Type != typeof(OnboardingStatusResponse))
            {
                return Task.CompletedTask;
            }

            if (schema.Properties is { } properties
                && properties.TryGetValue("status", out var statusSchema)
                && statusSchema is OpenApiSchema status)
            {
                status.Type = JsonSchemaType.String;
                status.Enum = Values.Select(value => (JsonNode)JsonValue.Create(value)!).ToList();
                status.Description = StatusDescription;
            }

            return Task.CompletedTask;
        }
    }
}
