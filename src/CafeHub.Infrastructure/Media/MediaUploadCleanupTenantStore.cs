using CafeHub.Application.Media.Contracts;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Master;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Media
{
    public sealed class MediaUploadCleanupTenantStore(MasterDbContext context)
        : IMediaUploadCleanupTenantStore
    {
        public async Task<IReadOnlyList<Guid>> ListActiveTenantIdsAsync(CancellationToken cancellationToken)
        {
            return await context.Tenants
                .AsNoTracking()
                .Join(
                    context.TenantDatabases.AsNoTracking(),
                    tenant => tenant.Id,
                    database => database.TenantId,
                    (tenant, database) => new { Tenant = tenant, Database = database })
                .Where(candidate =>
                    candidate.Tenant.LifecycleStatus == TenantLifecycleStatus.Active &&
                    candidate.Database.Status == TenantDatabaseStatus.Provisioned)
                .OrderBy(candidate => candidate.Tenant.Id)
                .Select(candidate => candidate.Tenant.Id)
                .ToListAsync(cancellationToken);
        }
    }
}
