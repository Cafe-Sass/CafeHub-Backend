using System.Diagnostics;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public interface ISeedProvisioningWaiter
    {
        Task<Result> WaitAsync(string slug, TimeSpan timeout, CancellationToken cancellationToken);
    }

    public sealed class SeedProvisioningWaiter(ITenantResolver resolver) : ISeedProvisioningWaiter
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

        public async Task<Result> WaitAsync(
            string slug,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            var started = Stopwatch.GetTimestamp();

            while (true)
            {
                var resolved = await resolver.ResolveAsync(slug, cancellationToken);
                if (resolved.IsSuccess && resolved.Value.State == TenantLifecycleStatus.Active)
                {
                    return Result.Success();
                }

                if (Stopwatch.GetElapsedTime(started) >= timeout)
                {
                    return Result.Failure(SeedErrors.ProvisioningTimedOut(slug, timeout));
                }

                await Task.Delay(PollInterval, cancellationToken);
            }
        }
    }
}
