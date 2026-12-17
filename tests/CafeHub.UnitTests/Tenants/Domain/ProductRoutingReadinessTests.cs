using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Tenants.Domain
{
    public sealed class ProductRoutingReadinessTests
    {
        [Fact]
        public void Create_ProducesTheSingletonWithTheGivenVerificationTime()
        {
            var verifiedAt = new DateTimeOffset(2026, 12, 17, 10, 30, 0, TimeSpan.Zero);

            var readiness = ProductRoutingReadiness.Create(verifiedAt);

            Assert.True(readiness.Singleton);
            Assert.Equal(verifiedAt, readiness.VerifiedAt);
        }
    }
}
