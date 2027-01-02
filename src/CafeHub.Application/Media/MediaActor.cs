using CafeHub.Application.Identity;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.Media
{
    internal static class MediaActor
    {
        internal static bool TryGetContext(
            ICurrentTenantUser currentUser,
            ITenantContextAccessor tenantContextAccessor,
            out Guid actorId,
            out TenantContext tenantContext)
        {
            tenantContext = tenantContextAccessor.GetRequired();
            actorId = currentUser.UserId.GetValueOrDefault();

            return tenantContext.IsActive
                && currentUser.IsAuthenticated
                && actorId != Guid.Empty
                && currentUser.TenantId == tenantContext.TenantId
                && !string.IsNullOrWhiteSpace(tenantContext.Slug);
        }
    }
}
