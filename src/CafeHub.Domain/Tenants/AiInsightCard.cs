namespace CafeHub.Domain.Tenants
{
    public enum AiInsightCardStatus
    {
        Open = 0,
        Dismissed = 1,
        Expired = 2,
    }

    public sealed class AiInsightCard
    {
        public const int MaximumCardKeyLength = 64;
        public const int MaximumTitleLength = 160;
        public const int MaximumObservationLength = 1000;
        public const int MaximumWhyItMattersLength = 600;
        public const int MaximumSuggestedActionLength = 600;
        public const int MaximumLinkTargetLength = 64;
        public const int MaximumRunIdLength = 64;

        private AiInsightCard()
        {
        }

        public Guid Id { get; private set; }

        public string CardKey { get; private set; } = string.Empty;

        public Guid? BranchId { get; private set; }

        public string Title { get; private set; } = string.Empty;

        public string Observation { get; private set; } = string.Empty;

        public string WhyItMatters { get; private set; } = string.Empty;

        public string SuggestedAction { get; private set; } = string.Empty;

        public string Evidence { get; private set; } = "[]";

        public string EvidenceStrength { get; private set; } = string.Empty;

        public string Severity { get; private set; } = string.Empty;

        public string LinkTarget { get; private set; } = string.Empty;

        public AiInsightCardStatus Status { get; private set; }

        public DateTimeOffset ValidUntil { get; private set; }

        public string LastRunId { get; private set; } = string.Empty;

        public DateTimeOffset? DismissedAt { get; private set; }

        public Guid? DismissedByUserId { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public bool HasExpired(DateTimeOffset now) =>
            Status == AiInsightCardStatus.Expired
            || (Status == AiInsightCardStatus.Open && ValidUntil <= now);

        public static AiInsightCard Create(
            Guid id,
            string cardKey,
            Guid? branchId,
            string title,
            string observation,
            string whyItMatters,
            string suggestedAction,
            string evidence,
            string evidenceStrength,
            string severity,
            string linkTarget,
            DateTimeOffset validUntil,
            string lastRunId,
            DateTimeOffset now)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The insight card id is required.", nameof(id));
            }

            if (branchId == Guid.Empty)
            {
                throw new ArgumentException("The insight card branch id cannot be empty.", nameof(branchId));
            }

            return new AiInsightCard
            {
                Id = id,
                CardKey = RequireText(cardKey, MaximumCardKeyLength, nameof(cardKey)),
                BranchId = branchId,
                Title = RequireText(title, MaximumTitleLength, nameof(title)),
                Observation = RequireText(observation, MaximumObservationLength, nameof(observation)),
                WhyItMatters = RequireText(whyItMatters, MaximumWhyItMattersLength, nameof(whyItMatters)),
                SuggestedAction = RequireText(suggestedAction, MaximumSuggestedActionLength, nameof(suggestedAction)),
                Evidence = RequireText(evidence, int.MaxValue, nameof(evidence)),
                EvidenceStrength = RequireText(evidenceStrength, 16, nameof(evidenceStrength)),
                Severity = RequireText(severity, 16, nameof(severity)),
                LinkTarget = RequireText(linkTarget, MaximumLinkTargetLength, nameof(linkTarget)),
                Status = AiInsightCardStatus.Open,
                ValidUntil = validUntil,
                LastRunId = RequireText(lastRunId, MaximumRunIdLength, nameof(lastRunId)),
                CreatedAt = now,
                UpdatedAt = now,
            };
        }

        public void Replace(
            Guid? branchId,
            string title,
            string observation,
            string whyItMatters,
            string suggestedAction,
            string evidence,
            string evidenceStrength,
            string severity,
            string linkTarget,
            DateTimeOffset validUntil,
            string lastRunId,
            DateTimeOffset now)
        {
            if (branchId == Guid.Empty)
            {
                throw new ArgumentException("The insight card branch id cannot be empty.", nameof(branchId));
            }

            BranchId = branchId;
            Title = RequireText(title, MaximumTitleLength, nameof(title));
            Observation = RequireText(observation, MaximumObservationLength, nameof(observation));
            WhyItMatters = RequireText(whyItMatters, MaximumWhyItMattersLength, nameof(whyItMatters));
            SuggestedAction = RequireText(suggestedAction, MaximumSuggestedActionLength, nameof(suggestedAction));
            Evidence = RequireText(evidence, int.MaxValue, nameof(evidence));
            EvidenceStrength = RequireText(evidenceStrength, 16, nameof(evidenceStrength));
            Severity = RequireText(severity, 16, nameof(severity));
            LinkTarget = RequireText(linkTarget, MaximumLinkTargetLength, nameof(linkTarget));
            Status = AiInsightCardStatus.Open;
            ValidUntil = validUntil;
            LastRunId = RequireText(lastRunId, MaximumRunIdLength, nameof(lastRunId));
            DismissedAt = null;
            DismissedByUserId = null;
            UpdatedAt = now;
        }

        public void Dismiss(Guid userId, DateTimeOffset now)
        {
            if (userId == Guid.Empty)
            {
                throw new ArgumentException("The dismissing user id is required.", nameof(userId));
            }

            Status = AiInsightCardStatus.Dismissed;
            DismissedAt = now;
            DismissedByUserId = userId;
            UpdatedAt = now;
        }

        private static string RequireText(string value, int maximumLength, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
            {
                throw new ArgumentException(
                    $"The value must be between 1 and {maximumLength} characters.",
                    parameterName);
            }

            return value;
        }
    }
}
