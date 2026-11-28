using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Media.Queries;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("t/{slug}/api/v1/guest/media")]
    public sealed class TenantGuestMediaController(
        ISender sender, ICorrelationIdAccessor correlationIdAccessor)
        : ControllerBase
    {
        [HttpGet("{**key}")]
        [AllowAnonymous]
        [TableQrEndpoint(IsGuest = true)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
        public async Task<IActionResult> Get(
            [FromRoute] string? key,
            CancellationToken cancellationToken)
        {
            var result = await sender.Send(new GetGuestMediaQuery(key), cancellationToken);
            if (result.IsFailure)
            {
                await GuestQrProblem.WriteNotFoundAsync(HttpContext, correlationIdAccessor, cancellationToken);
                return new EmptyResult();
            }

            Response.Headers.CacheControl = SecurityHeaderValues.PublicImageCacheControlValue;
            Response.Headers.XContentTypeOptions = SecurityHeaderValues.XContentTypeOptionsValue;
            return File(result.Value.Content, result.Value.ContentType);
        }
    }
}
