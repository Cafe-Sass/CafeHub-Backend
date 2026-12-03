using CafeHub.Application;
using CafeHub.Application.Seeding;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedRunStateRegistrationTests
    {
        [Fact]
        public void SeedRunStateIsScopedSoConcurrentRequestsDoNotShareMutableState()
        {
            var services = new ServiceCollection();
            services.AddApplication();

            var descriptor = Assert.Single(
                services,
                service => service.ServiceType == typeof(SeedRunState));

            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        }
    }
}
