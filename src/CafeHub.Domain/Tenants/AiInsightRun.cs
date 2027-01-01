namespace CafeHub.Domain.Tenants
{
    public sealed class AiInsightRun
    {
        private AiInsightRun()
        {
        }

        public Guid Id { get; private set; }

        public string RunId { get; private set; } = string.Empty;

        public DateTimeOffset ProcessedAt { get; private set; }

        public int Received { get; private set; }

        public int Created { get; private set; }

        public int Updated { get; private set; }

        public int SkippedDismissed { get; private set; }

        public int Expired { get; private set; }

        public static AiInsightRun Create(
            Guid id,
            string runId,
            DateTimeOffset processedAt,
            int received,
            int created,
            int updated,
            int skippedDismissed,
            int expired)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The insight run id is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(runId) || runId.Length > AiInsightCard.MaximumRunIdLength)
            {
                throw new ArgumentException(
                    $"The run id must be between 1 and {AiInsightCard.MaximumRunIdLength} characters.",
                    nameof(runId));
            }

            if (received < 0 || created < 0 || updated < 0 || skippedDismissed < 0 || expired < 0)
            {
                throw new ArgumentException("The insight run counts cannot be negative.", nameof(received));
            }

            return new AiInsightRun
            {
                Id = id,
                RunId = runId,
                ProcessedAt = processedAt,
                Received = received,
                Created = created,
                Updated = updated,
                SkippedDismissed = skippedDismissed,
                Expired = expired,
            };
        }
    }
}
