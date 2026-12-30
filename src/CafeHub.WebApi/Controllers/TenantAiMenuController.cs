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
    [Route("t/{slug}/api/v1/ai/menu/items")]
    [AllowAnonymous]
    [ServiceFilter(typeof(AiServiceKeyAuthorizationFilter))]
    public sealed class TenantAiMenuController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpGet]
        [AllowedQueryParameters]
        [ProducesResponseType<IReadOnlyList<AiMenuItem>>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<IReadOnlyList<AiMenuItem>>> List(CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetAiMenuItemsQuery(), cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
