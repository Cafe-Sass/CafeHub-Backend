using CafeHub.Application.Seeding;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedClockTests
    {
        [Fact]
        public void GetUtcNow_InsideTheScope_ReturnsTheScopedTime()
        {
            var clock = new SeedClock();
            var scopedTime = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);

            using (clock.BeginScope(scopedTime))
            {
                Assert.Equal(scopedTime, clock.GetUtcNow());
            }
        }

        [Fact]
        public void GetUtcNow_OutsideTheScope_ReturnsTheRealTime()
        {
            var clock = new SeedClock();
            var scopedTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

            using (clock.BeginScope(scopedTime))
            {
                Assert.Equal(scopedTime, clock.GetUtcNow());
            }

            Assert.True((TimeProvider.System.GetUtcNow() - clock.GetUtcNow()).Duration() < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public void NestedScopes_RestoreThePreviousTimeWhenDisposed()
        {
            var clock = new SeedClock();
            var outer = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);
            var inner = outer.AddHours(2);

            using (clock.BeginScope(outer))
            {
                using (clock.BeginScope(inner))
                {
                    Assert.Equal(inner, clock.GetUtcNow());
                }

                Assert.Equal(outer, clock.GetUtcNow());
            }
        }
    }
}
