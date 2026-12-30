using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Printing;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Ai
{
    public sealed class AiServiceKeyAuthenticator(IAiServiceKeyStore store)
    {
        public async Task<Result<AiServiceKeyAccess>> AuthenticateAsync(
            string? presentedKey,
            Guid tenantId,
            CancellationToken cancellationToken)
        {
            if (tenantId == Guid.Empty || !ConnectorKeys.IsWellFormed(presentedKey))
            {
                return Result.Failure<AiServiceKeyAccess>(AiErrors.ServiceKeyUnauthorized());
            }

            var presentedHash = ConnectorKeys.Hash(presentedKey!);
            var key = await store.FindByKeyHashAsync(presentedHash, cancellationToken);
            if (key is null
                || !ConnectorKeys.Matches(key.KeyHash, presentedHash)
                || key.Status != AiServiceKeyStatus.Active
                || key.TenantId != tenantId)
            {
                return Result.Failure<AiServiceKeyAccess>(AiErrors.ServiceKeyUnauthorized());
            }

            return Result.Success(key);
        }
    }
}
