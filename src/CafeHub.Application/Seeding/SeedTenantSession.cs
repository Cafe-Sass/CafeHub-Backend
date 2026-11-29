namespace CafeHub.Application.Seeding
{
    public sealed class SeedTenantSession
    {
        private readonly AsyncLocal<SeedTenantIdentity?> current = new();

        public SeedTenantIdentity? Current => current.Value;

        public IDisposable Begin(SeedTenantIdentity identity)
        {
            var previous = current.Value;
            current.Value = identity;

            return new Scope(this, previous);
        }

        private sealed class Scope(SeedTenantSession session, SeedTenantIdentity? previous) : IDisposable
        {
            public void Dispose()
            {
                session.current.Value = previous;
            }
        }
    }

    public sealed record SeedTenantIdentity(
        Guid TenantId,
        Guid UserId,
        IReadOnlyCollection<string> Roles,
        Guid? BranchId,
        bool IsStaff = false);
}
