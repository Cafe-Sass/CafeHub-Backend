using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Identity;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Queries;
using CafeHub.Application.Pagination;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/menu/imports")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public sealed class TenantMenuImportsController(ISender sender, ICorrelationIdAccessor correlationIdAccessor)
        : ControllerBase
    {
        [HttpPost]
        [TenantAuthorize(TenantPermissions.MenuImport)]
        [Consumes("multipart/form-data")]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status201Created, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Create(
            [FromRoute] string slug,
            [FromForm] CreateMenuImportRequest request,
            CancellationToken cancellationToken)
        {
            using var content = request.File?.OpenReadStream();
            var result = await sender.Send(new CreateMenuImportSessionCommand(content), cancellationToken);
            return result.IsSuccess
                ? CreatedAtAction(nameof(Get), new { slug, id = result.Value.Id }, result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet]
        [TenantAuthorize(TenantPermissions.MenuImport)]
        [ProducesResponseType<OffsetPage<MenuImportSessionResponse>>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<OffsetPage<MenuImportSessionResponse>>> List(
            [FromQuery] OffsetPageRequest paging, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ListMenuImportSessionsQuery(paging), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet("{id:guid}")]
        [TenantAuthorize(TenantPermissions.MenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Get(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetMenuImportSessionQuery(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/extract")]
        [TenantAuthorize(TenantPermissions.MenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Extract(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ExtractMenuImportCommand(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
