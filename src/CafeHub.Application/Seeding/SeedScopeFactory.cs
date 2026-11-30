using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.Application.Seeding
{
    public interface ISeedScopeFactory
    {
        Task<TResult> RunAsync<TResult>(
            Func<IServiceProvider, CancellationToken, Task<TResult>> useCase,
            CancellationToken cancellationToken);
    }

    public sealed class SeedScopeFactory(IServiceScopeFactory scopeFactory) : ISeedScopeFactory
    {
        public async Task<TResult> RunAsync<TResult>(
            Func<IServiceProvider, CancellationToken, Task<TResult>> useCase,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(useCase);

            await using var scope = scopeFactory.CreateAsyncScope();

            return await useCase(scope.ServiceProvider, cancellationToken);
        }
    }
}
