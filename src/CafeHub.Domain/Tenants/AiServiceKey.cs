namespace CafeHub.Domain.Tenants
{
    public sealed class AiServiceKey
    {
        public const int MaximumNameLength = 64;
        public const int KeyHashLength = 64;

        private AiServiceKey()
        {
        }

        public Guid Id { get; private set; }

        public Guid TenantId { get; private set; }

        public string Name { get; private set; } = string.Empty;

        public string KeyHash { get; private set; } = string.Empty;

        public AiServiceKeyStatus Status { get; private set; }

        public DateTimeOffset? RevokedAt { get; private set; }

        public Guid? RevokedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public Guid? CreatedBy { get; private set; }

        public Guid? UpdatedBy { get; private set; }

        public static AiServiceKey Create(
            Guid id,
            Guid tenantId,
            string name,
            string keyHash,
            DateTimeOffset now,
            Guid? actorId)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The AI service key id is required.", nameof(id));
            }

            if (tenantId == Guid.Empty)
            {
                throw new ArgumentException("The tenant id is required.", nameof(tenantId));
            }

            if (!IsValidName(name))
            {
                throw new ArgumentException(
                    $"The AI service key name must be 1 to {MaximumNameLength} characters without control characters.",
                    nameof(name));
            }

            if (!IsValidKeyHash(keyHash))
            {
                throw new ArgumentException(
                    $"The AI service key hash must be {KeyHashLength} lowercase hexadecimal characters.",
                    nameof(keyHash));
            }

            return new AiServiceKey
            {
                Id = id,
                TenantId = tenantId,
                Name = name.Trim(),
                KeyHash = keyHash,
                Status = AiServiceKeyStatus.Active,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
                UpdatedBy = actorId,
            };
        }

        public void Rotate(string keyHash, DateTimeOffset now, Guid? actorId)
        {
            if (Status != AiServiceKeyStatus.Active)
            {
                throw new InvalidOperationException("Only an active AI service key can be rotated.");
            }

            if (!IsValidKeyHash(keyHash))
            {
                throw new ArgumentException(
                    $"The AI service key hash must be {KeyHashLength} lowercase hexadecimal characters.",
                    nameof(keyHash));
            }

            KeyHash = keyHash;
            UpdatedAt = now;
            UpdatedBy = actorId;
        }

        public bool Revoke(DateTimeOffset now, Guid? actorId)
        {
            if (Status == AiServiceKeyStatus.Revoked)
            {
                return false;
            }

            Status = AiServiceKeyStatus.Revoked;
            RevokedAt = now;
            RevokedBy = actorId;
            UpdatedAt = now;
            UpdatedBy = actorId;
            return true;
        }

        public static bool IsValidName(string? name)
        {
            var trimmed = name?.Trim();
            return !string.IsNullOrEmpty(trimmed)
                && trimmed.Length <= MaximumNameLength
                && !trimmed.Any(char.IsControl);
        }

        public static bool IsValidKeyHash(string? keyHash) =>
            keyHash is { Length: KeyHashLength }
            && keyHash.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }
}
