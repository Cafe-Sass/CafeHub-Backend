using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Media
{
    internal sealed class FakeMediaUploadStore : IMediaUploadStore
    {
        private readonly Dictionary<Guid, MediaUpload> uploads = new();

        public int Count => uploads.Count;

        public IReadOnlyCollection<MediaUpload> All => uploads.Values;

        public Task AddAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            uploads.Add(upload.Id, upload);
            return Task.CompletedTask;
        }

        public Task<MediaUpload?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(uploads.TryGetValue(id, out var upload) ? upload : null);

        public Task<IReadOnlyList<MediaUpload>> ListCleanupCandidatesAsync(
            DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        {
            IReadOnlyList<MediaUpload> candidates = uploads.Values
                .Where(upload => upload.ExpiresAt <= now || upload.Status != MediaUploadStatus.Pending)
                .OrderBy(upload => upload.ExpiresAt)
                .Take(batchSize)
                .ToArray();
            return Task.FromResult(candidates);
        }

        public Task SaveAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            uploads[upload.Id] = upload;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(MediaUpload upload, CancellationToken cancellationToken)
        {
            uploads.Remove(upload.Id);
            return Task.CompletedTask;
        }

        public void Seed(MediaUpload upload) => uploads[upload.Id] = upload;
    }

    internal sealed class FakeMediaUploadCleanupTenantStore(IEnumerable<Guid> tenantIds)
        : IMediaUploadCleanupTenantStore
    {
        public Task<IReadOnlyList<Guid>> ListActiveTenantIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(tenantIds.ToArray());
    }

    internal sealed class FakeTenantRegistryReader(TenantRegistration? registration) : ITenantRegistryReader
    {
        public Task<TenantRegistration?> FindBySlugAsync(string normalizedSlug, CancellationToken cancellationToken) =>
            Task.FromResult(registration is not null && registration.Slug == normalizedSlug ? registration : null);

        public Task<TenantRegistration?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(registration is not null && registration.TenantId == tenantId ? registration : null);
    }

    internal sealed class FakeTenantContextSetter : ITenantContextSetter
    {
        public TenantContext? LastContext { get; private set; }

        public void Set(TenantContext tenantContext) => LastContext = tenantContext;
    }
}
