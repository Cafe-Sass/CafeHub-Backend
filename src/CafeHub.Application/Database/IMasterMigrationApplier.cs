namespace CafeHub.Application.Database
{
    public interface IMasterMigrationApplier
    {
        Task<MasterMigrationApplyResult> ApplyAsync(CancellationToken cancellationToken);
    }
}
