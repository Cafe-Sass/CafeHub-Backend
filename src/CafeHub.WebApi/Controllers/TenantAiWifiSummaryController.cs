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
    [Route("t/{slug}/api/v1/ai/wifi/summary")]
    [AllowAnonymous]
    [ServiceFilter(typeof(AiServiceKeyAuthorizationFilter))]
    public sealed class TenantAiWifiSummaryController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpGet]
        [AllowedQueryParameters("from", "to", "branch_id")]
        [ProducesResponseType<AiWifiSummary>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<AiWifiSummary>> Get(
            [FromQuery(Name = "from")] DateOnly? from,
            [FromQuery(Name = "to")] DateOnly? to,
            [FromQuery(Name = "branch_id")] Guid? branchId,
            CancellationToken cancellationToken = default)
        {
            var result = await sender.Send(
                new GetAiWifiSummaryQuery
                {
                    From = from,
                    To = to,
                    BranchId = branchId,
                },
                cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
