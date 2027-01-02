using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile.Commands;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Commands;
using CafeHub.Application.Media.DTOs;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.Media;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/cafe-profile/logo/uploads")]
    public sealed class TenantCafeLogoUploadsController(
        ISender sender, ICorrelationIdAccessor correlationIdAccessor) : ControllerBase
    {
        [HttpPost]
        [TenantAuthorize(TenantPermissions.CafeProfileManage)]
        [ProducesResponseType<MediaUploadInitiationResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        public async Task<ActionResult<MediaUploadInitiationResponse>> Initiate(
            InitiateMediaUploadRequest request, CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new InitiateMediaUploadCommand(MediaPurpose.BrandingImage, request.ContentType),
                cancellationToken);
            return result.IsSuccess
                ? Ok(MediaUploadUrlFormatter.ToAbsolute(Request, result.Value))
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpPost("{uploadId:guid}/confirm")]
        [TenantAuthorize(TenantPermissions.CafeProfileManage)]
        [ProducesResponseType<CafeProfileResponse>(StatusCodes.Status200OK, "application/json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
        public async Task<ActionResult<CafeProfileResponse>> Confirm(
            [FromRoute] Guid uploadId, CancellationToken cancellationToken)
        {
            var result = await sender.Send(new ConfirmCafeLogoUploadCommand(uploadId), cancellationToken);
            return result.IsSuccess
                ? Ok(result.Value)
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
