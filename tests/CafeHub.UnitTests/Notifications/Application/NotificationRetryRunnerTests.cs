using CafeHub.Application.Notifications;
using CafeHub.Domain.Notifications;
using CafeHub.Infrastructure.Metrics;
using CafeHub.UnitTests.Metrics;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class NotificationRetryRunnerTests
    {
        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

        private readonly ApplicationMetrics metrics = new();

        [Fact]
        public async Task Runner_WhenTheSenderFailsThenSucceedsRecordsOneSuccess()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var clock = new MutableTimeProvider(Now);
            var options = new NotificationRetryOptions();
            var dispatcher = new NotificationDispatcher(
                store, sender, options, clock, NullLogger<NotificationDispatcher>.Instance, metrics);
            var runner = new NotificationRetryRunner(
                store, sender, options, clock, NullLogger<NotificationRetryRunner>.Instance, metrics);

            sender.FailNext();
            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            clock.Advance(TimeSpan.FromMinutes(1));
            sender.SucceedNext();
            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);

            var attempt = Assert.Single(store.Attempts);
            Assert.Equal(NotificationAttemptState.Sent, attempt.State);
            Assert.Equal(1, attempt.Attempts);
            Assert.Equal(clock.Now, attempt.SentAt);
            Assert.Equal(2, sender.Messages.Count);

            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);
            Assert.Equal(2, sender.Messages.Count);
        }

        [Fact]
        public async Task Runner_AbandonsAfterTheLastAttemptFails()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var clock = new MutableTimeProvider(Now);
            var options = new NotificationRetryOptions();
            var dispatcher = new NotificationDispatcher(
                store, sender, options, clock, NullLogger<NotificationDispatcher>.Instance, metrics);
            var runner = new NotificationRetryRunner(
                store, sender, options, clock, NullLogger<NotificationRetryRunner>.Instance, metrics);

            sender.FailNext();
            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);

            clock.Advance(TimeSpan.FromMinutes(1));
            sender.FailNext();
            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);

            var attempt = Assert.Single(store.Attempts);
            Assert.Equal(NotificationAttemptState.Failed, attempt.State);
            Assert.Equal(2, attempt.Attempts);
            Assert.Equal(clock.Now.AddMinutes(5), attempt.NextRetryAt);

            clock.Advance(TimeSpan.FromMinutes(5));
            sender.FailNext();
            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);

            Assert.Equal(NotificationAttemptState.Abandoned, attempt.State);
            Assert.Equal(3, attempt.Attempts);
            Assert.Null(attempt.NextRetryAt);
        }

        [Fact]
        public async Task Runner_WhenARetryFailsEmitsTheNotificationFailureCounter()
        {
            using var collector = new MetricCollector("cafehub.notifications.failed");
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var clock = new MutableTimeProvider(Now);
            var options = new NotificationRetryOptions();
            var dispatcher = new NotificationDispatcher(
                store, sender, options, clock, NullLogger<NotificationDispatcher>.Instance, metrics);
            var runner = new NotificationRetryRunner(
                store, sender, options, clock, NullLogger<NotificationRetryRunner>.Instance, metrics);

            sender.FailNext();
            await dispatcher.DispatchAsync(
                Message(), NotificationDedupeKeys.TenantReady(TenantId), CancellationToken.None);
            clock.Advance(TimeSpan.FromMinutes(1));
            sender.FailNext();
            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);

            var measurements = collector.All("cafehub.notifications.failed");
            Assert.Equal(2, measurements.Count);
            Assert.All(measurements, measurement => Assert.Equal("TenantReady", measurement.Tags["kind"]));
        }

        [Fact]
        public async Task Runner_WithNoDueAttemptDoesNothing()
        {
            var store = new InMemoryNotificationAttemptStore();
            var sender = new ScriptedNotificationSender();
            var clock = new MutableTimeProvider(Now);
            var runner = new NotificationRetryRunner(
                store,
                sender,
                new NotificationRetryOptions(),
                clock,
                NullLogger<NotificationRetryRunner>.Instance,
                metrics);

            var attempt = NotificationAttempt.Create(
                Guid.CreateVersion7(),
                "TenantReady",
                TenantId,
                NotificationDedupeKeys.TenantReady(TenantId),
                NotificationTemplateKeys.TenantReady,
                "owner@example.test",
                new Dictionary<string, string> { ["cafeName"] = "Cafe Name" },
                Now);
            attempt.MarkSent(Now);
            store.Attempts.Add(attempt);

            await runner.RunOnceAsync("worker-1", TimeSpan.FromMinutes(5), CancellationToken.None);

            Assert.Empty(sender.Messages);
            Assert.Equal(NotificationAttemptState.Sent, attempt.State);
        }

        private static NotificationMessage Message()
        {
            return NotificationMessage.TenantReady(TenantId, "owner@example.test", "Cafe Name", "my-cafe");
        }
    }
}
