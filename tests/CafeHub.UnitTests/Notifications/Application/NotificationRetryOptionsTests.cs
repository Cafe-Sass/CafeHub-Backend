using CafeHub.Application.Notifications;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class NotificationRetryOptionsTests
    {
        [Fact]
        public void Policy_AppliesTheConfiguredDelaysUntilTheAttemptBound()
        {
            var options = new NotificationRetryOptions();

            Assert.Equal(TimeSpan.FromMinutes(1), options.GetDelayAfter(1));
            Assert.Equal(TimeSpan.FromMinutes(5), options.GetDelayAfter(2));
            Assert.Null(options.GetDelayAfter(3));
        }

        [Fact]
        public void Policy_KeepsTheThirdDelayForAHigherAttemptBound()
        {
            var options = new NotificationRetryOptions
            {
                MaxAttempts = 4,
                RetryDelaySeconds = [60, 300, 1800],
            };

            Assert.Equal(TimeSpan.FromMinutes(30), options.GetDelayAfter(3));
            Assert.Null(options.GetDelayAfter(4));
            Assert.Empty(options.Validate());
        }

        [Fact]
        public void Validate_RefusesDelaysThatDoNotGrow()
        {
            var options = new NotificationRetryOptions
            {
                MaxAttempts = 3,
                RetryDelaySeconds = [300, 300],
            };

            var problems = options.Validate();

            Assert.Contains(problems, problem => problem.Contains("must grow", StringComparison.Ordinal));
        }
    }
}
