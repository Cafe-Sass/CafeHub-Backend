using CafeHub.Application.Identity;
using CafeHub.Application.Seeding;

namespace CafeHub.WebApi.Authorization
{
    public sealed class SeedAwareCurrentTenantUser(
        HttpContextCurrentTenantUser httpUser,
        SeedTenantSession session) : ICurrentTenantUser
    {
        private SeedTenantIdentity? Seed => session.Current;

        public bool IsAuthenticated => Seed is not null || httpUser.IsAuthenticated;

        public Guid? UserId => Seed?.UserId ?? httpUser.UserId;

        public Guid? TenantId => Seed?.TenantId ?? httpUser.TenantId;

        public IReadOnlyCollection<string> Roles => Seed?.Roles ?? httpUser.Roles;

        public Guid? BranchId => Seed?.BranchId ?? httpUser.BranchId;

        public TenantAccountAccess? AccountAccess => Seed is null
            ? httpUser.AccountAccess
            : new TenantAccountAccess(
                Seed.IsStaff,
                SessionVersion: null,
                HasActiveBranch: Seed.BranchId is not null)
            {
                BranchId = Seed.BranchId,
            };
    }
}
