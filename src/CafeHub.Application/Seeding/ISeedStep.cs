using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Seeding
{
    public interface ISeedStep
    {
        string Name { get; }

        Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken);
    }
}
