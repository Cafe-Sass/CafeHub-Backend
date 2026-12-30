using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Ai
{
    public static class AiErrors
    {
        public const string TenantNotFoundCode = "Ai.TenantNotFound";
        public const string KeyNotFoundCode = "Ai.KeyNotFound";
        public const string KeyRevokedCode = "Ai.KeyRevoked";
        public const string ServiceKeyUnauthorizedCode = "Ai.ServiceKeyUnauthorized";
        public const string StatusInvalidCode = "Ai.StatusInvalid";

        public static Error TenantNotFound() =>
            Error.NotFound(TenantNotFoundCode, "The tenant was not found.");

        public static Error KeyNotFound() =>
            Error.NotFound(KeyNotFoundCode, "The AI service key was not found.");

        public static Error KeyRevoked() =>
            Error.Conflict(KeyRevokedCode, "A revoked AI service key cannot be rotated.");

        public static Error ServiceKeyUnauthorized() =>
            Error.Unauthorized(ServiceKeyUnauthorizedCode, "The AI service key is not valid.");

        public static Error StatusInvalid() =>
            Error.Validation(
                StatusInvalidCode,
                "The status filter must be Pending, Accepted, Rejected, or Expired.");
    }
}
