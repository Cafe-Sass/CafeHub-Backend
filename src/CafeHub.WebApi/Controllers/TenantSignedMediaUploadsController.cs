using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Media.Commands;
using CafeHub.WebApi.Errors;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/media/uploads")]
    public sealed class TenantSignedMediaUploadsController(
        ISender sender, ICorrelationIdAccessor correlationIdAccessor) : ControllerBase
    {
        [HttpPut("{uploadId:guid}/content")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        public async Task<IActionResult> Put(
            [FromRoute] Guid uploadId,
            [FromQuery(Name = "expires")] long? expires,
            [FromQuery(Name = "signature")] string? signature,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(
                new UploadSignedMediaCommand(
                    uploadId,
                    expires,
                    signature,
                    Request.ContentType,
                    Request.Body),
                cancellationToken);
            return result.IsSuccess
                ? NoContent()
                : result.ToProblemResult(HttpContext, correlationIdAccessor);
        }
    }
}
