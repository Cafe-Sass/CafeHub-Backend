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
    [Route("t/{slug}/api/v1/ai/staff/attendance")]
    [AllowAnonymous]
    [ServiceFilter(typeof(AiServiceKeyAuthorizationFilter))]
    public sealed class TenantAiStaffAttendanceController(
        ISender sender,
        ICorrelationIdAccessor? correlationIdAccessor = null)
        : ControllerBase
    {
        [HttpGet]
        [AllowedQueryParameters("date", "branch_id", "page", "pageSize")]
        [ProducesResponseType<OffsetPage<AiStaffAttendanceItem>>(StatusCodes.Status200OK, "application/json")]
        public async Task<ActionResult<OffsetPage<AiStaffAttendanceItem>>> List(
            [FromQuery(Name = "date")] DateOnly? date,
            [FromQuery(Name = "branch_id")] Guid? branchId,
            [FromQuery(Name = "page")] int page = 1,
            [FromQuery(Name = "pageSize")] int? pageSize = null,
            CancellationToken cancellationToken = default)
        {
            var result = await sender.Send(
                new GetAiStaffAttendanceQuery
                {
                    Date = date,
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
