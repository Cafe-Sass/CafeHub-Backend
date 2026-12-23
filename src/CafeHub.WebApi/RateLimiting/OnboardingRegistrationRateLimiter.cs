using System.Threading.RateLimiting;

namespace CafeHub.WebApi.RateLimiting
{
    public sealed class OnboardingRegistrationRateLimiter : IDisposable
    {
        private readonly PartitionedRateLimiter<string> emailLimiter;
        private readonly PartitionedRateLimiter<string> ipLimiter;

        public OnboardingRegistrationRateLimiter(AuthRateLimitOptions? options = null)
        {
            var bound = options ?? new AuthRateLimitOptions();
            emailLimiter = CreateLimiter(bound);
            ipLimiter = CreateLimiter(bound);
        }

        public RateLimitLease AcquireEmail(string partitionKey) => emailLimiter.AttemptAcquire(partitionKey);

        public RateLimitLease AcquireIp(string partitionKey) => ipLimiter.AttemptAcquire(partitionKey);

        public void Dispose()
        {
            emailLimiter.Dispose();
            ipLimiter.Dispose();
        }

        private static PartitionedRateLimiter<string> CreateLimiter(AuthRateLimitOptions options) =>
            PartitionedRateLimiter.Create<string, string>(partitionKey =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = options.PermitLimit,
                        QueueLimit = 0,
                        Window = options.Window,
                    }));
    }
}
