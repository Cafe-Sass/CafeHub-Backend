namespace CafeHub.Domain.Notifications
{
    public sealed class NotificationAttempt
    {
        private NotificationAttempt()
        {
            Values = new Dictionary<string, string>();
        }

        public Guid Id { get; private set; }

        public string Kind { get; private set; } = string.Empty;

        public Guid TenantId { get; private set; }

        public string DedupeKey { get; private set; } = string.Empty;

        public string TemplateKey { get; private set; } = string.Empty;

        public string RecipientEmail { get; private set; } = string.Empty;

        public IReadOnlyDictionary<string, string> Values { get; private set; }

        public NotificationAttemptState State { get; private set; }

        public int Attempts { get; private set; }

        public string? LastErrorCode { get; private set; }

        public DateTimeOffset? NextRetryAt { get; private set; }

        public DateTimeOffset? SentAt { get; private set; }

        public DateTimeOffset? LeaseExpiresAt { get; private set; }

        public string? LeasedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public static NotificationAttempt Create(
            Guid id,
            string kind,
            Guid tenantId,
            string dedupeKey,
            string templateKey,
            string recipientEmail,
            IReadOnlyDictionary<string, string> values,
            DateTimeOffset createdAt)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The notification attempt id is required.", nameof(id));
            }

            RequireBoundedText(kind, nameof(kind), 64);
            RequireBoundedText(dedupeKey, nameof(dedupeKey), 200);
            RequireBoundedText(templateKey, nameof(templateKey), 128);
            RequireBoundedText(recipientEmail, nameof(recipientEmail), 320);

            if (tenantId == Guid.Empty)
            {
                throw new ArgumentException("The tenant id is required.", nameof(tenantId));
            }

            ArgumentNullException.ThrowIfNull(values);

            return new NotificationAttempt
            {
                Id = id,
                Kind = kind,
                TenantId = tenantId,
                DedupeKey = dedupeKey,
                TemplateKey = templateKey,
                RecipientEmail = recipientEmail,
                Values = new Dictionary<string, string>(values, StringComparer.Ordinal),
                State = NotificationAttemptState.Pending,
                Attempts = 0,
                CreatedAt = createdAt,
                UpdatedAt = createdAt,
            };
        }

        public void MarkSent(DateTimeOffset now)
        {
            if (State == NotificationAttemptState.Sent || State == NotificationAttemptState.Abandoned)
            {
                throw new InvalidOperationException("A sent or abandoned notification attempt cannot be sent again.");
            }

            State = NotificationAttemptState.Sent;
            SentAt = now;
            NextRetryAt = null;
            LeasedBy = null;
            LeaseExpiresAt = null;
            UpdatedAt = now;
        }

        public void MarkFailed(DateTimeOffset now, string errorCode, DateTimeOffset nextRetryAt)
        {
            RequireRetryableState();
            RequireBoundedText(errorCode, nameof(errorCode), 128);

            if (nextRetryAt <= now)
            {
                throw new ArgumentOutOfRangeException(nameof(nextRetryAt), "The next retry time must be in the future.");
            }

            Attempts++;
            State = NotificationAttemptState.Failed;
            LastErrorCode = errorCode;
            NextRetryAt = nextRetryAt;
            LeasedBy = null;
            LeaseExpiresAt = null;
            UpdatedAt = now;
        }

        public void MarkAbandoned(DateTimeOffset now, string errorCode)
        {
            RequireRetryableState();
            RequireBoundedText(errorCode, nameof(errorCode), 128);

            Attempts++;
            State = NotificationAttemptState.Abandoned;
            LastErrorCode = errorCode;
            NextRetryAt = null;
            LeasedBy = null;
            LeaseExpiresAt = null;
            UpdatedAt = now;
        }

        private void RequireRetryableState()
        {
            if (State == NotificationAttemptState.Sent || State == NotificationAttemptState.Abandoned)
            {
                throw new InvalidOperationException("A sent or abandoned notification attempt cannot fail again.");
            }
        }

        private static void RequireBoundedText(string value, string parameterName, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("The value is required.", parameterName);
            }

            if (value.Length > maxLength || value.Any(char.IsControl))
            {
                throw new ArgumentException($"The value must be at most {maxLength} characters and must not contain control characters.", parameterName);
            }
        }
    }
}
