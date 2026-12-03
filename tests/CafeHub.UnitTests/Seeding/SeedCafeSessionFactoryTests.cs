using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Seeding;
using CafeHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedCafeSessionFactoryTests
    {
        [Fact]
        public async Task AFailedOpenDisposesItsServiceScope()
        {
            var scope = new RecordingScope();
            var factory = new SeedCafeSessionFactory(
                new RecordingScopeFactory(scope),
                new SeedTenantSession(),
                new SeedOptions { DemoPassword = "Str0ng!DemoPassword" },
                null!);

            var result = await factory.OpenAsync("demo-nagma", "owner@demo-nagma.test", CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.True(scope.Disposed);
        }

        private sealed class RecordingScopeFactory(RecordingScope scope) : IServiceScopeFactory
        {
            public IServiceScope CreateScope() => scope;
        }

        private sealed class RecordingScope : IServiceScope, IServiceProvider
        {
            public bool Disposed { get; private set; }

            public IServiceProvider ServiceProvider => this;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(ITenantResolver) ? new FailingTenantResolver() : null;

            public void Dispose() => Disposed = true;
        }

        private sealed class FailingTenantResolver : ITenantResolver
        {
            public Task<Result<ResolvedTenant>> ResolveAsync(
                string rawSlug,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Failure<ResolvedTenant>(SeedErrors.TenantNotReady(rawSlug)));
        }
    }
}
