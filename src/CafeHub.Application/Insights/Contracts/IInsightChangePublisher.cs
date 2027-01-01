namespace CafeHub.Application.Insights.Contracts
{
    public sealed record InsightCardsChange(
        string? RunId,
        IReadOnlyList<AiInsightChangedCard> Cards,
        DateTimeOffset ChangedAt);

    public interface IInsightChangePublisher
    {
        Task PublishAsync(InsightCardsChange change, CancellationToken cancellationToken);
    }
}
