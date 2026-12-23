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
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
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
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<OffsetPage<MenuImportSessionResponse>>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<OffsetPage<MenuImportSessionResponse>>> List(
            [FromQuery] OffsetPageRequest paging, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ListMenuImportSessionsQuery(paging), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet("{id:guid}")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Get(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetMenuImportSessionQuery(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/extract")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Extract(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ExtractMenuImportCommand(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet("{id:guid}/items")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<IReadOnlyList<MenuImportDraftItemResponse>>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<IReadOnlyList<MenuImportDraftItemResponse>>> GetItems(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetMenuImportDraftItemsQuery(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPut("{id:guid}/items/{itemId:guid}")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportDraftItemResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<MenuImportDraftItemResponse>> UpdateItem(
            [FromRoute] Guid id,
            [FromRoute] Guid itemId,
            [FromBody] UpdateMenuImportDraftItemRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new UpdateMenuImportDraftItemCommand(
                    id,
                    itemId,
                    request.CategoryName,
                    request.ParentCategoryName,
                    request.ProductName,
                    request.SizeName,
                    request.Price),
                cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpDelete("{id:guid}/items/{itemId:guid}")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<IActionResult> RemoveItem(
            [FromRoute] Guid id, [FromRoute] Guid itemId, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new RemoveMenuImportDraftItemCommand(id, itemId), cancellationToken);
            return result.IsSuccess
                ? NoContent()
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/discard")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Discard(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new DiscardMenuImportCommand(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/apply")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Apply(
            [FromRoute] Guid id,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new ApplyMenuImportCommand(id) { IdempotencyKey = idempotencyKey }, cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
