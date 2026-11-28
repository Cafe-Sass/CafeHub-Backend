using Microsoft.AspNetCore.Http;

namespace CafeHub.WebApi.Controllers
{
    public sealed record UpdateCafeLogoRequest(IFormFile? File);
}
