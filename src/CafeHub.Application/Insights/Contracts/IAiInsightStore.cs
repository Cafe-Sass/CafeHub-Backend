namespace CafeHub.Application.Insights.Contracts
{
    public sealed record AiInsightEvidence(string Key, decimal Value);

    public sealed record AiInsightCardData(
        string CardKey,
        Guid? BranchId,
        string Title,
        string Observation,
        string WhyItMatters,
        string SuggestedAction,
        IReadOnlyList<AiInsightEvidence> Evidence,
        string EvidenceStrength,
        string Severity,
        string LinkTarget,
        DateTimeOffset ValidUntil);

    public sealed record AiInsightIngestData(string RunId, IReadOnlyList<AiInsightCardData> Cards);

    public sealed record AiInsightChangedCard(Guid Id, Guid? BranchId);

    public sealed record AiInsightIngestOutcome(
        Guid RunEntityId,
        string RunId,
        int Received,
        int Created,
        int Updated,
        int SkippedDismissed,
        int Expired,
        IReadOnlyList<AiInsightChangedCard> ChangedCards,
        bool IsReplay);

    public sealed record StoredAiInsightCard(
        Guid Id,
        string CardKey,
        Guid? BranchId,
        string Title,
        string Observation,
        string WhyItMatters,
        string SuggestedAction,
        IReadOnlyList<AiInsightEvidence> Evidence,
        string EvidenceStrength,
        string Severity,
        string LinkTarget,
        string Status,
        DateTimeOffset ValidUntil,
        DateTimeOffset UpdatedAt);

    public sealed record AiInsightDismissal(
        bool Found,
        bool AlreadyDismissed,
        Guid? BranchId,
        string CardKey);

    public interface IAiInsightStore
    {
        Task<IReadOnlyList<Guid>> ListBranchIdsAsync(CancellationToken cancellationToken);

        Task<AiInsightIngestOutcome> IngestAsync(
            AiInsightIngestData data,
            DateTimeOffset now,
            CancellationToken cancellationToken);

        Task<IReadOnlyList<StoredAiInsightCard>> ListActiveAsync(
            Guid? scopeBranchId,
            bool isOwner,
            DateTimeOffset now,
            CancellationToken cancellationToken);

        Task<AiInsightDismissal> DismissAsync(
            Guid id,
            Guid? scopeBranchId,
            bool isOwner,
            Guid userId,
            DateTimeOffset now,
            CancellationToken cancellationToken);
    }
}
