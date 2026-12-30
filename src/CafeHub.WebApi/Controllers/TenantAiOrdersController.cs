using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.Application.Pagination;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.Filters;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/ai/orders")]
    [AllowAnonymous]
    [ServiceFilter(typeof(AiServiceKeyAuthorizationFilter))]
    public sealed class TenantAiOrdersController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpGet]
        [AllowedQueryParameters("status", "from", "to", "branch_id", "page", "pageSize")]
        [ProducesResponseType<OffsetPage<AiOrderItem>>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<OffsetPage<AiOrderItem>>> List(
            [FromQuery(Name = "status")] string? status,
            [FromQuery(Name = "from")] DateOnly? from,
            [FromQuery(Name = "to")] DateOnly? to,
            [FromQuery(Name = "branch_id")] Guid? branchId,
            [FromQuery(Name = "page")] int page = 1,
            [FromQuery(Name = "pageSize")] int? pageSize = null,
            CancellationToken cancellationToken = default)
        {
            var result = await sender.Send(
                new GetAiOrdersQuery
                {
                    Status = status,
                    From = from,
                    To = to,
                    BranchId = branchId,
                    Page = page,
                    PageSize = pageSize,
                },
                cancellationToken);

            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
