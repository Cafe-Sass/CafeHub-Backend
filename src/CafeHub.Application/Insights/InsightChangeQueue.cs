using CafeHub.Application.Insights.Contracts;

namespace CafeHub.Application.Insights
{
    public sealed class InsightChangeQueue : IInsightChangeQueue
    {
        private readonly List<InsightCardsChange> pending = [];

        public void Enqueue(InsightCardsChange change)
        {
            ArgumentNullException.ThrowIfNull(change);
            pending.Add(change);
        }

        public IReadOnlyList<InsightCardsChange> Drain()
        {
            var drained = pending.ToArray();
            pending.Clear();
            return drained;
        }

        public void Clear() => pending.Clear();
    }
}
