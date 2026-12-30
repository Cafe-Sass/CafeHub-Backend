using CafeHub.Application.Ai.Contracts;
using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Persistence.Master.Ai
{
    internal sealed class AiServiceKeyStore(MasterDbContext context) : IAiServiceKeyStore
    {
        public async Task<AiServiceKeyAccess?> FindByKeyHashAsync(
            string keyHash,
            CancellationToken cancellationToken) =>
            await context.AiServiceKeys.AsNoTracking()
                .Where(key => key.KeyHash == keyHash)
                .Select(key => new AiServiceKeyAccess(
                    key.Id,
                    key.TenantId,
                    key.Name,
                    key.KeyHash,
                    key.Status))
                .FirstOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<AiServiceKey>> ListByTenantAsync(
            Guid tenantId,
            CancellationToken cancellationToken) =>
            await context.AiServiceKeys.AsNoTracking()
                .Where(key => key.TenantId == tenantId)
                .OrderBy(key => key.CreatedAt)
                .ThenBy(key => key.Id)
                .ToListAsync(cancellationToken);

        public Task<AiServiceKey?> FindByIdAsync(
            Guid tenantId,
            Guid keyId,
            CancellationToken cancellationToken) =>
            context.AiServiceKeys.FirstOrDefaultAsync(
                key => key.TenantId == tenantId && key.Id == keyId,
                cancellationToken);

        public void Add(AiServiceKey key) => context.AiServiceKeys.Add(key);
    }
}
