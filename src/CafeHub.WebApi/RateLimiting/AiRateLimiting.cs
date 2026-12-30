using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using CafeHub.WebApi.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.WebApi.RateLimiting
{
    public static class AiRateLimiting
    {
        public const int PermitLimit = 120;
        public const int WindowSeconds = 60;
        public const string UnknownPartitionKey = "unknown";

        public static string GetPartitionKey(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);

            var presentedKey = httpContext.Request.Headers[AiServiceKeyAuthorizationFilter.HeaderName].ToString();
            return string.IsNullOrEmpty(presentedKey)
                ? UnknownPartitionKey
                : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(presentedKey)))
                    .ToLowerInvariant();
        }

        public static ObjectResult CreateRejection(HttpContext httpContext, RateLimitLease lease) =>
            GlobalRateLimitRejectionWriter.CreateResult(httpContext, lease);
    }

    public sealed class AiRateLimiter : IDisposable
    {
        private readonly PartitionedRateLimiter<string> limiter =
            PartitionedRateLimiter.Create<string, string>(partitionKey =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = AiRateLimiting.PermitLimit,
                        QueueLimit = 0,
                        Window = TimeSpan.FromSeconds(AiRateLimiting.WindowSeconds),
                    }));

        public RateLimitLease Acquire(string partitionKey) => limiter.AttemptAcquire(partitionKey);

        public void Dispose() => limiter.Dispose();
    }
}
