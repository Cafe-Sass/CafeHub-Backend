namespace CafeHub.Domain.Tenants
{
    public sealed class PushSubscription
    {
        public const int MaximumEndpointLength = 2048;
        public const int MaximumKeyLength = 512;

        private PushSubscription()
        {
        }

        public Guid Id { get; private set; }

        public Guid UserId { get; private set; }

        public string Endpoint { get; private set; } = string.Empty;

        public string P256dh { get; private set; } = string.Empty;

        public string Auth { get; private set; } = string.Empty;

        public DateTimeOffset? ExpiresAt { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public Guid? CreatedBy { get; private set; }

        public Guid? UpdatedBy { get; private set; }

        public static PushSubscription Create(
            Guid id,
            Guid userId,
            string endpoint,
            string p256dh,
            string auth,
            DateTimeOffset? expiresAt,
            DateTimeOffset now)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The push subscription id is required.", nameof(id));
            }

            if (userId == Guid.Empty)
            {
                throw new ArgumentException("The push subscription user id is required.", nameof(userId));
            }

            return new PushSubscription
            {
                Id = id,
                UserId = userId,
                Endpoint = ValidateEndpoint(endpoint),
                P256dh = ValidateKey(p256dh, nameof(p256dh)),
                Auth = ValidateKey(auth, nameof(auth)),
                ExpiresAt = expiresAt,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = userId,
                UpdatedBy = userId,
            };
        }

        public void Update(
            Guid userId,
            string p256dh,
            string auth,
            DateTimeOffset? expiresAt,
            DateTimeOffset now)
        {
            if (userId == Guid.Empty)
            {
                throw new ArgumentException("The push subscription user id is required.", nameof(userId));
            }

            UserId = userId;
            P256dh = ValidateKey(p256dh, nameof(p256dh));
            Auth = ValidateKey(auth, nameof(auth));
            ExpiresAt = expiresAt;
            UpdatedAt = now;
            UpdatedBy = userId;
        }

        private static string ValidateEndpoint(string endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > MaximumEndpointLength)
            {
                throw new ArgumentException(
                    $"The push endpoint must be between 1 and {MaximumEndpointLength} characters.",
                    nameof(endpoint));
            }

            return endpoint;
        }

        private static string ValidateKey(string key, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > MaximumKeyLength)
            {
                throw new ArgumentException(
                    $"The push subscription key must be between 1 and {MaximumKeyLength} characters.",
                    parameterName);
            }

            return key;
        }
    }
}
