using CafeHub.Application.Media.Contracts;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Media
{
    public sealed class MediaUploadStore(TenantDbContext context) : IMediaUploadStore
    {
        public async Task AddAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            context.MediaUploads.Add(upload);
            await context.SaveChangesAsync(cancellationToken);
        }

        public async Task<MediaUpload?> FindAsync(Guid id, CancellationToken cancellationToken)
        {
            return await context.MediaUploads.FirstOrDefaultAsync(upload => upload.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<MediaUpload>> ListCleanupCandidatesAsync(
            DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        {
            return await context.MediaUploads
                .Where(upload => upload.ExpiresAt <= now || upload.Status != MediaUploadStatus.Pending)
                .OrderBy(upload => upload.ExpiresAt)
                .Take(batchSize)
                .ToListAsync(cancellationToken);
        }

        public async Task SaveAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            if (context.Entry(upload).State == EntityState.Detached)
            {
                context.MediaUploads.Update(upload);
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        public async Task RemoveAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            context.MediaUploads.Remove(upload);
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
