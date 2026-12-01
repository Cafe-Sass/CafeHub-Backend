using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Seeding
{
    public interface ISeedCafeStep
    {
        string Name { get; }

        Task<Result<SeedStepOutcome>> ExecuteAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken);
    }
}
