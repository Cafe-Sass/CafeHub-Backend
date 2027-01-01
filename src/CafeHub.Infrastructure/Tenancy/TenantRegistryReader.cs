using CafeHub.Application.Tenancy;
using CafeHub.Infrastructure.Persistence.Master;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Tenancy
{
    internal sealed class TenantRegistryReader(MasterDbContext context) : ITenantRegistryReader
    {
        private readonly Dictionary<string, TenantRegistration?> bySlug = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, TenantRegistration?> byId = new();

        public async Task<TenantRegistration?> FindBySlugAsync(string normalizedSlug, CancellationToken cancellationToken)
        {
            if (bySlug.TryGetValue(normalizedSlug, out var cached))
            {
                return cached;
            }

            var registration = await FindAsync(
                context.Tenants.Where(tenant => tenant.Slug == normalizedSlug), cancellationToken);
            Remember(registration);
            bySlug[normalizedSlug] = registration;
            return registration;
        }

        public async Task<TenantRegistration?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            if (byId.TryGetValue(tenantId, out var cached))
            {
                return cached;
            }

            var registration = await FindAsync(
                context.Tenants.Where(tenant => tenant.Id == tenantId), cancellationToken);
            Remember(registration);
            byId[tenantId] = registration;
            return registration;
        }

        private void Remember(TenantRegistration? registration)
        {
            if (registration is null)
            {
                return;
            }

            bySlug[registration.Slug] = registration;
            byId[registration.TenantId] = registration;
        }

        private Task<TenantRegistration?> FindAsync(
            IQueryable<global::CafeHub.Domain.Tenants.Tenant> tenants,
            CancellationToken cancellationToken)
        {
            return tenants
                .AsNoTracking()
                .Select(tenant => new TenantRegistration(
                    tenant.Id,
                    tenant.Slug,
                    tenant.LifecycleStatus,
                    context.TenantDatabases
                        .Where(database => database.TenantId == tenant.Id)
                        .Select(database => (string?)database.SecretReference)
                        .FirstOrDefault()))
                .FirstOrDefaultAsync(cancellationToken);
        }
    }
}
