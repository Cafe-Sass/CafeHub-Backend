namespace CafeHub.Application.Insights.Contracts
{
    public interface IInsightChangeQueue
    {
        void Enqueue(InsightCardsChange change);

        IReadOnlyList<InsightCardsChange> Drain();

        void Clear();
    }
}
