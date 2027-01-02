namespace CafeHub.Application.Media.Contracts
{
    public interface IMediaUploadCleanupRunner
    {
        Task RunOnceAsync(CancellationToken cancellationToken);
    }

    public interface IMediaUploadCleanupTenantStore
    {
        Task<IReadOnlyList<Guid>> ListActiveTenantIdsAsync(CancellationToken cancellationToken);
    }
}
