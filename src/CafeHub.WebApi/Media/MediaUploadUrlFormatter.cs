using CafeHub.Application.Media.DTOs;
using Microsoft.AspNetCore.Http;

namespace CafeHub.WebApi.Media
{
    public static class MediaUploadUrlFormatter
    {
        public static MediaUploadInitiationResponse ToAbsolute(HttpRequest request, MediaUploadInitiationResponse response)
        {
            if (!response.UploadUrl.StartsWith('/')
                || !request.Host.HasValue
                || string.IsNullOrWhiteSpace(request.Scheme))
            {
                return response;
            }

            return response with
            {
                UploadUrl = $"{request.Scheme}://{request.Host}{request.PathBase}{response.UploadUrl}",
            };
        }
    }
}
