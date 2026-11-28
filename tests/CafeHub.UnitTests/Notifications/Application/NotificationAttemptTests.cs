using CafeHub.Domain.Notifications;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class NotificationAttemptTests
    {
        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Create_StartsPendingWithoutAttemptsOrRetry()
        {
            var attempt = CreateAttempt();

            Assert.Equal(NotificationAttemptState.Pending, attempt.State);
            Assert.Equal(0, attempt.Attempts);
            Assert.Null(attempt.NextRetryAt);
            Assert.Null(attempt.LastErrorCode);
            Assert.Null(attempt.SentAt);
            Assert.Equal(Now, attempt.CreatedAt);
            Assert.Equal(Now, attempt.UpdatedAt);
        }

        [Fact]
        public void MarkSent_RecordsTheSingleSuccessfulSend()
        {
            var attempt = CreateAttempt();

            attempt.MarkSent(Now.AddMinutes(1));

            Assert.Equal(NotificationAttemptState.Sent, attempt.State);
            Assert.Equal(Now.AddMinutes(1), attempt.SentAt);
            Assert.Null(attempt.NextRetryAt);
            Assert.Throws<InvalidOperationException>(() => attempt.MarkSent(Now.AddMinutes(2)));
        }

        [Fact]
        public void MarkFailed_SchedulesTheRetryAndCountsTheAttempt()
        {
            var attempt = CreateAttempt();

            attempt.MarkFailed(
                Now.AddMinutes(1),
                "Notifications.SendFailed",
                Now.AddMinutes(2));

            Assert.Equal(NotificationAttemptState.Failed, attempt.State);
            Assert.Equal(1, attempt.Attempts);
            Assert.Equal("Notifications.SendFailed", attempt.LastErrorCode);
            Assert.Equal(Now.AddMinutes(2), attempt.NextRetryAt);
            Assert.Null(attempt.SentAt);
        }

        [Fact]
        public void MarkAbandoned_KeepsTheLastErrorCodeAndClearsTheRetry()
        {
            var attempt = CreateAttempt();
            attempt.MarkFailed(Now.AddMinutes(1), "Notifications.SendFailed", Now.AddMinutes(2));

            attempt.MarkAbandoned(Now.AddMinutes(3), "Notifications.SendFailed");

            Assert.Equal(NotificationAttemptState.Abandoned, attempt.State);
            Assert.Equal(2, attempt.Attempts);
            Assert.Null(attempt.NextRetryAt);
            Assert.Equal("Notifications.SendFailed", attempt.LastErrorCode);
            Assert.Throws<InvalidOperationException>(() => attempt.MarkSent(Now.AddMinutes(4)));
        }

        private static NotificationAttempt CreateAttempt()
        {
            return NotificationAttempt.Create(
                Guid.CreateVersion7(),
                "TenantReady",
                TenantId,
                "TenantReady:" + TenantId,
                "tenant.ready",
                "owner@example.test",
                new Dictionary<string, string> { ["cafeName"] = "Cafe Name" },
                Now);
        }
    }
}
