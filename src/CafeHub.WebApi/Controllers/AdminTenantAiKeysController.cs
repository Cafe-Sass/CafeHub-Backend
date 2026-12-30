using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Commands;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("api/v1/admin/tenants/{tenantId:guid}/ai-keys")]
    [Authorize(Policy = PlatformAuthorizationPolicies.SuperAdmin)]
    public sealed class AdminTenantAiKeysController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpPost]
        [ProducesResponseType<AiServiceKeyCreatedResponse>(StatusCodes.Status201Created, "application/json")]
        public async Task<ActionResult<AiServiceKeyCreatedResponse>> Create(
            Guid tenantId,
            [FromBody] CreateAiServiceKeyRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new CreateAiServiceKeyCommand(tenantId, request.Name),
                cancellationToken);

            return result.IsSuccess
                ? CreatedAtAction(nameof(List), new { tenantId }, result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet]
        [ProducesResponseType<IReadOnlyList<AiServiceKeyResponse>>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<IReadOnlyList<AiServiceKeyResponse>>> List(
            Guid tenantId,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ListAiServiceKeysQuery(tenantId), cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{keyId:guid}/rotate")]
        [ProducesResponseType<AiServiceKeyCreatedResponse>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<AiServiceKeyCreatedResponse>> Rotate(
            Guid tenantId,
            Guid keyId,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new RotateAiServiceKeyCommand(tenantId, keyId),
                cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{keyId:guid}/revoke")]
        [ProducesResponseType<AiServiceKeyResponse>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<AiServiceKeyResponse>> Revoke(
            Guid tenantId,
            Guid keyId,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new RevokeAiServiceKeyCommand(tenantId, keyId),
                cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }

    public sealed record CreateAiServiceKeyRequest(string Name);
}
