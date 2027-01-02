using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Media.Contracts
{
    public interface IMediaUploadStore
    {
        Task AddAsync(MediaUpload upload, CancellationToken cancellationToken);

        Task<MediaUpload?> FindAsync(Guid id, CancellationToken cancellationToken);

        Task<IReadOnlyList<MediaUpload>> ListCleanupCandidatesAsync(
            DateTimeOffset now,
            int batchSize,
            CancellationToken cancellationToken);

        Task SaveAsync(MediaUpload upload, CancellationToken cancellationToken);

        Task RemoveAsync(MediaUpload upload, CancellationToken cancellationToken);
    }
}
