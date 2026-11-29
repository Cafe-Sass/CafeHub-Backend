using CafeHub.Application.Notifications;
using CafeHub.Domain.Notifications;
using CafeHub.Infrastructure.Metrics;
using CafeHub.UnitTests.Metrics;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class NotificationDispatcherTests
    {
        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task Dispatch_RecordsTheAttemptAndMarksItSentOnce()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var dispatcher = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);

            var result = await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var attempt = Assert.Single(store.Attempts);
            Assert.Equal(NotificationAttemptState.Sent, attempt.State);
            Assert.Equal(NotificationDedupeKeys.TenantReady(TenantId), attempt.DedupeKey);
            Assert.Equal("TenantReady", attempt.Kind);
            Assert.Equal(0, attempt.Attempts);
            Assert.Equal(Now, attempt.SentAt);
            Assert.Single(sender.Messages);
        }

        [Fact]
        public async Task Dispatch_WithARecordedKeyNeverSendsOrRecordsASecondTime()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var first = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);
            await first.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            var second = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now.AddMinutes(1));
            var result = await second.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(1, store.AddCount);
            Assert.Single(store.Attempts);
            Assert.Single(sender.Messages);
        }

        [Fact]
        public async Task Dispatch_WithARecordedFailureReportsTheDuplicateWithoutSending()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            sender.FailNext();
            var dispatcher = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);
            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            var repeated = await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            Assert.True(repeated.IsFailure);
            Assert.Equal(NotificationErrors.AlreadyRecordedCode, repeated.Error!.Code);
            Assert.Single(sender.Messages);
        }

        [Fact]
        public async Task Dispatch_WhenTheSendFailsSchedulesTheFirstDelay()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            sender.FailNext("Notifications.DeliveryFailed");
            var dispatcher = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);

            var result = await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            Assert.True(result.IsFailure);
            var attempt = Assert.Single(store.Attempts);
            Assert.Equal(NotificationAttemptState.Failed, attempt.State);
            Assert.Equal(1, attempt.Attempts);
            Assert.Equal(Now.AddMinutes(1), attempt.NextRetryAt);
            Assert.Equal("Notifications.DeliveryFailed", attempt.LastErrorCode);
            Assert.Null(attempt.SentAt);
        }

        [Fact]
        public async Task Dispatch_WhenTheSendFailsEmitsTheNotificationFailureCounter()
        {
            using var collector = new MetricCollector("cafehub.notifications.failed");
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            sender.FailNext();
            var dispatcher = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);

            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            var measurement = collector.Single("cafehub.notifications.failed");
            Assert.Equal(1, measurement.Value);
            Assert.Equal("TenantReady", measurement.Tags["kind"]);
        }

        [Fact]
        public async Task Dispatch_AbandonsAfterTheLastPermittedAttempt()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            sender.FailNext();
            var dispatcher = CreateDispatcher(
                store,
                sender,
                new NotificationRetryOptions { MaxAttempts = 1, RetryDelaySeconds = [60] },
                Now);

            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            var attempt = Assert.Single(store.Attempts);
            Assert.Equal(NotificationAttemptState.Abandoned, attempt.State);
            Assert.Equal(1, attempt.Attempts);
            Assert.Null(attempt.NextRetryAt);
            Assert.Equal(NotificationErrors.SendFailedCode, attempt.LastErrorCode);
        }

        [Fact]
        public async Task Dispatch_RejectsAMissingDedupeKeyWithoutRecording()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var dispatcher = CreateDispatcher(store, sender, new NotificationRetryOptions(), Now);

            var result = await dispatcher.DispatchAsync(Message(), " ", CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(NotificationErrors.InvalidDedupeKeyCode, result.Error!.Code);
            Assert.Empty(store.Attempts);
            Assert.Empty(sender.Messages);
        }

        [Fact]
        public void DedupeKeys_NameTheEventAndItsSubject()
        {
            var tenantId = Guid.CreateVersion7();
            var alertId = Guid.CreateVersion7();
            var renewalRequestId = Guid.CreateVersion7();

            Assert.Equal($"TenantReady:{tenantId:D}", NotificationDedupeKeys.TenantReady(tenantId));
            Assert.Equal($"InventoryAlert:{alertId:D}", NotificationDedupeKeys.InventoryAlert(alertId));
            Assert.Equal(
                $"RenewalRequested:{renewalRequestId:D}",
                NotificationDedupeKeys.RenewalRequested(renewalRequestId));
        }

        private static NotificationDispatcher CreateDispatcher(
            InMemoryNotificationAttemptStore store,
            ScriptedNotificationSender sender,
            NotificationRetryOptions options,
            DateTimeOffset now)
        {
            return new NotificationDispatcher(
                store,
                sender,
                options,
                new MutableTimeProvider(now),
                NullLogger<NotificationDispatcher>.Instance,
                new ApplicationMetrics());
        }

        private static NotificationMessage Message()
        {
            return NotificationMessage.TenantReady(TenantId, "owner@example.test", "Cafe Name", "my-cafe");
        }
    }
}
