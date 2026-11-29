namespace CafeHub.Application.Seeding
{
    public sealed class SeedSummaryStore
    {
        private SeedSummary? lastSummary;

        public SeedSummary? Last => Volatile.Read(ref lastSummary);

        public void Record(SeedSummary summary)
        {
            Volatile.Write(ref lastSummary, summary);
        }
    }
}
