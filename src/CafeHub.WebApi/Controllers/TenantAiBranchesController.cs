using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.Filters;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/ai/branches")]
    [AllowAnonymous]
    [ServiceFilter(typeof(AiServiceKeyAuthorizationFilter))]
    public sealed class TenantAiBranchesController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpGet]
        [AllowedQueryParameters]
        [ProducesResponseType<IReadOnlyList<AiBranchItem>>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<IReadOnlyList<AiBranchItem>>> List(CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetAiBranchesQuery(), cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
