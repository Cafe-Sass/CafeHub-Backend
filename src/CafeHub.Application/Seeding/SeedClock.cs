namespace CafeHub.Application.Seeding
{
    public sealed class SeedClock : TimeProvider
    {
        private readonly AsyncLocal<DateTimeOffset?> scopedTime = new();

        public override DateTimeOffset GetUtcNow()
        {
            return scopedTime.Value ?? TimeProvider.System.GetUtcNow();
        }

        public IDisposable BeginScope(DateTimeOffset now)
        {
            var previous = scopedTime.Value;
            scopedTime.Value = now;

            return new Scope(this, previous);
        }

        private sealed class Scope(SeedClock clock, DateTimeOffset? previous) : IDisposable
        {
            public void Dispose()
            {
                clock.scopedTime.Value = previous;
            }
        }
    }
}
