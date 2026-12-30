using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Identity;
using CafeHub.Application.PushNotifications.Commands;
using CafeHub.Application.PushNotifications.DTOs;
using CafeHub.Application.PushNotifications.Queries;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route(TenantRouteConstants.ApiV1 + "/me/push-subscriptions")]
    public sealed class TenantPushSubscriptionsController : ControllerBase
    {
        private readonly ISender sender;
        private readonly ICorrelationIdAccessor? correlationIdAccessor;

        public TenantPushSubscriptionsController(ISender sender, ICorrelationIdAccessor? correlationIdAccessor = null)
        {
            this.sender = sender ?? throw new ArgumentNullException(nameof(sender));
            this.correlationIdAccessor = correlationIdAccessor;
        }

        [HttpGet("vapid-key")]
        [TenantAuthorize(TenantPolicies.TenantUser)]
        [ProducesResponseType<VapidKeyResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
        public async Task<ActionResult<VapidKeyResponse>> GetVapidKey(CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetVapidKeyQuery(), cancellationToken);
            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost]
        [TenantAuthorize(TenantPermissions.OrdersView)]
        [ProducesResponseType<PushSubscriptionResponse>(StatusCodes.Status201Created, "application/json")]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
        public async Task<ActionResult<PushSubscriptionResponse>> Subscribe(
            [FromRoute] string slug,
            [FromBody] SubscribePushRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new SubscribePushCommand
                {
                    Endpoint = request.Endpoint,
                    ExpirationTime = request.ExpirationTime,
                    P256dh = request.Keys?.P256dh,
                    Auth = request.Keys?.Auth,
                },
                cancellationToken);
            if (result.IsSuccess)
            {
                return Created(
                    $"/t/{slug}/api/v1/me/push-subscriptions/{result.Value.Id}",
                    result.Value);
            }

            return result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpDelete("{id:guid}")]
        [TenantAuthorize(TenantPolicies.TenantUser)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        public async Task<ActionResult> Unsubscribe(Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new UnsubscribePushCommand(id), cancellationToken);
            return result.IsSuccess
                ? NoContent()
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
