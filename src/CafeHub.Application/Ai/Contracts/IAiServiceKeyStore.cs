using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Ai.Contracts
{
    public sealed record AiServiceKeyAccess(
        Guid Id,
        Guid TenantId,
        string Name,
        string KeyHash,
        AiServiceKeyStatus Status);

    public interface IAiServiceKeyStore
    {
        Task<AiServiceKeyAccess?> FindByKeyHashAsync(
            string keyHash,
            CancellationToken cancellationToken);

        Task<IReadOnlyList<AiServiceKey>> ListByTenantAsync(
            Guid tenantId,
            CancellationToken cancellationToken);

        Task<AiServiceKey?> FindByIdAsync(
            Guid tenantId,
            Guid keyId,
            CancellationToken cancellationToken);

        void Add(AiServiceKey key);
    }
}
