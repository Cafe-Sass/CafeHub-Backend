using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CafeHub.WebApi.Authorization
{
    public sealed class AiServiceKeyAuthorizationFilter(
        AiServiceKeyAuthenticator authenticator,
        AiRateLimiter rateLimiter,
        ITenantContextAccessor tenantContextAccessor,
        ICorrelationIdAccessor correlationIdAccessor) : IAsyncAuthorizationFilter
    {
        public const string HeaderName = "X-AI-Key";

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var lease = rateLimiter.Acquire(AiRateLimiting.GetPartitionKey(context.HttpContext));
            if (!lease.IsAcquired)
            {
                var rejection = AiRateLimiting.CreateRejection(context.HttpContext, lease);
                lease.Dispose();
                context.Result = rejection;
                return;
            }

            context.HttpContext.Response.RegisterForDispose(lease);
            var presentedKey = context.HttpContext.Request.Headers[HeaderName].ToString();
            var tenantId = tenantContextAccessor.GetRequired().TenantId;
            var result = await authenticator.AuthenticateAsync(
                presentedKey,
                tenantId,
                context.HttpContext.RequestAborted);
            if (result.IsFailure)
            {
                context.Result = Result.Failure(result.Error!).ToProblemResult(
                    context.HttpContext,
                    correlationIdAccessor);
                return;
            }

            context.HttpContext.SetAiServiceKey(result.Value);
        }
    }

    internal static class AiServiceKeyHttpContextItems
    {
        private const string ItemKey = "CafeHub.AiServiceKey";

        internal static void SetAiServiceKey(this HttpContext context, AiServiceKeyAccess key) =>
            context.Items[ItemKey] = key;

        internal static AiServiceKeyAccess GetAiServiceKey(this HttpContext context) =>
            context.Items[ItemKey] as AiServiceKeyAccess
            ?? throw new InvalidOperationException("The AI service key was not authenticated.");
    }
}
