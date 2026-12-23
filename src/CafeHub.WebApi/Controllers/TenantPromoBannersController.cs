using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Identity;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.Commands;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Promotions.Queries;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/promotions/banners")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public sealed class TenantPromoBannersController(
        ISender sender, ICorrelationIdAccessor correlationIdAccessor) : ControllerBase
    {
        [HttpGet]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<OffsetPage<PromoBannerResponse>>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<OffsetPage<PromoBannerResponse>>> List(
            [FromQuery] OffsetPageRequest paging, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ListPromoBannersQuery(paging), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet("{id:guid}")]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<PromoBannerResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<PromoBannerResponse>> Get(
            [FromRoute] Guid id, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetPromoBannerQuery(id), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [Consumes("multipart/form-data")]
        [ProducesResponseType<PromoBannerResponse>(StatusCodes.Status201Created, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<PromoBannerResponse>> Create(
            [FromRoute] string slug,
            [FromForm] CreatePromoBannerRequest request,
            CancellationToken cancellationToken)
        {
            using var image = request.Image?.OpenReadStream();
            var result = await sender.Send(
                new CreatePromoBannerCommand(
                    request.Title,
                    request.Text,
                    request.StartsAt,
                    request.EndsAt,
                    request.SortOrder,
                    image),
                cancellationToken);
            return result.IsSuccess
                ? CreatedAtAction(nameof(Get), new { slug, id = result.Value.Id }, result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPut("{id:guid}")]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<PromoBannerResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<PromoBannerResponse>> Update(
            [FromRoute] Guid id,
            [FromBody] UpdatePromoBannerRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new UpdatePromoBannerCommand(
                    id,
                    request.Title,
                    request.Text,
                    request.StartsAt,
                    request.EndsAt,
                    request.ConcurrencyToken),
                cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPut("order")]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<IReadOnlyList<PromoBannerResponse>>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<IReadOnlyList<PromoBannerResponse>>> Reorder(
            [FromBody] ReorderPromoBannersRequest request, CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new ReorderPromoBannersCommand(request.OrderedIds), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/deactivate")]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<PromoBannerResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<PromoBannerResponse>> Deactivate(
            [FromRoute] Guid id,
            [FromBody] PromoBannerLifecycleRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new DeactivatePromoBannerCommand(id, request.ConcurrencyToken), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{id:guid}/reactivate")]
        [TenantAuthorize(TenantPermissions.CafePromotionsManage)]
        [ProducesResponseType<PromoBannerResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<PromoBannerResponse>> Reactivate(
            [FromRoute] Guid id,
            [FromBody] PromoBannerLifecycleRequest request,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new ReactivatePromoBannerCommand(id, request.ConcurrencyToken), cancellationToken);
            return result.IsSuccess ? Ok(result.Value) : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
