namespace CafeHub.Application.Insights.DTOs
{
    public sealed record InsightsEvidence(
        string Key,
        decimal Value);

    public sealed record InsightsCard(
        string Title,
        IReadOnlyList<InsightsEvidence> Evidence,
        string Recommendation,
        double Confidence)
    {
        public Guid? Id { get; init; }

        public string? CardKey { get; init; }

        public string? Severity { get; init; }

        public string? Observation { get; init; }

        public string? WhyItMatters { get; init; }

        public string? SuggestedAction { get; init; }

        public string? EvidenceStrength { get; init; }

        public string? Link { get; init; }

        public Guid? BranchId { get; init; }

        public DateTimeOffset? ValidUntil { get; init; }

        public string? Status { get; init; }
    }

    public sealed record InsightsResponse(
        string Source,
        DateTimeOffset GeneratedAt,
        IReadOnlyList<InsightsCard> Cards,
        string? Reason);

    public sealed record DismissInsightResponse(
        Guid Id,
        string Status);
}
