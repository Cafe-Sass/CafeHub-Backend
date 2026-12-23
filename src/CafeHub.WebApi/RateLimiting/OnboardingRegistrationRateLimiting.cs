using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.RateLimiting
{
    public static class OnboardingRegistrationRateLimiting
    {
        public const string UnknownPartitionKey = "unknown";

        public static string GetPartitionKey(string? email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return UnknownPartitionKey;
            }

            var normalized = email.Trim().ToLowerInvariant();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
        }

        public static ObjectResult CreateRejection(HttpContext httpContext, RateLimitLease lease) =>
            AuthRateLimitRejectionWriter.CreateResult(httpContext, lease);
    }
}
