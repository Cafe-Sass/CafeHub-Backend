namespace CafeHub.Application.Database
{
    public interface IMasterMigrationBackend
    {
        Task<IAsyncDisposable> AcquireLockAsync(CancellationToken cancellationToken);

        IReadOnlyList<string> GetKnownMigrationIds();

        Task<IReadOnlyList<string>> GetAppliedMigrationIdsAsync(CancellationToken cancellationToken);

        Task ApplyMigrationAsync(string migrationId, CancellationToken cancellationToken);
    }
}
