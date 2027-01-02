using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Commands;
using CafeHub.Application.Media.DTOs;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.Media;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/menu/imports/uploads")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public sealed class TenantMenuImportUploadsController(
        ISender sender, ICorrelationIdAccessor correlationIdAccessor) : ControllerBase
    {
        [HttpPost]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MediaUploadInitiationResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        public async Task<ActionResult<MediaUploadInitiationResponse>> Initiate(
            InitiateMediaUploadRequest request, CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new InitiateMediaUploadCommand(MediaPurpose.MenuImport, request.ContentType),
                cancellationToken);
            return result.IsSuccess
                ? Ok(MediaUploadUrlFormatter.ToAbsolute(Request, result.Value))
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{uploadId:guid}/confirm")]
        [TenantAuthorize(TenantPermissions.CafeMenuImport)]
        [ProducesResponseType<MenuImportSessionResponse>(StatusCodes.Status201Created, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        public async Task<ActionResult<MenuImportSessionResponse>> Confirm(
            [FromRoute] string slug,
            [FromRoute] Guid uploadId,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(new CreateMenuImportFromUploadCommand(uploadId), cancellationToken);
            if (result.IsFailure)
            {
                return result.ToProblemResult(HttpContext, correlationIdAccessor);
            }

            return CreatedAtAction(
                nameof(TenantMenuImportsController.Get),
                "TenantMenuImports",
                new { slug, id = result.Value.Id },
                result.Value);
        }
    }
}
