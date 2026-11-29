using CafeHub.Application.Abstractions.Metrics;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Notifications
{
    public sealed class NotificationDispatcher(
        INotificationAttemptStore store,
        INotificationSender sender,
        NotificationRetryOptions retryOptions,
        TimeProvider timeProvider,
        ILogger<NotificationDispatcher> logger,
        IApplicationMetrics metrics) : INotificationDispatcher
    {
        public async Task<Result> DispatchAsync(
            NotificationMessage message,
            string dedupeKey,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(message);

            if (string.IsNullOrWhiteSpace(dedupeKey) || dedupeKey.Length > 200)
            {
                return Result.Failure(NotificationErrors.InvalidDedupeKey());
            }

            var existing = await store.FindByDedupeKeyAsync(dedupeKey, cancellationToken);
            if (existing is not null)
            {
                return existing.State == NotificationAttemptState.Sent
                    ? Result.Success()
                    : Result.Failure(NotificationErrors.AlreadyRecorded());
            }

            var now = timeProvider.GetUtcNow();
            var attempt = NotificationAttempt.Create(
                Guid.CreateVersion7(),
                message.Kind.ToString(),
                message.TenantId,
                dedupeKey,
                message.TemplateKey,
                message.RecipientEmail,
                message.Values,
                now);

            var recorded = await store.AddAsync(attempt, cancellationToken);
            if (recorded.IsFailure)
            {
                return recorded;
            }

            return await DeliverAsync(attempt, message, cancellationToken);
        }

        private async Task<Result> DeliverAsync(
            NotificationAttempt attempt,
            NotificationMessage message,
            CancellationToken cancellationToken)
        {
            Result sendResult;
            try
            {
                sendResult = await sender.SendAsync(message, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Notification attempt {AttemptId} for tenant {TenantId} failed before the provider answered.",
                    attempt.Id,
                    attempt.TenantId);
                sendResult = Result.Failure(NotificationErrors.SendFailed());
            }

            var now = timeProvider.GetUtcNow();
            if (sendResult.IsSuccess)
            {
                attempt.MarkSent(now);
                await store.UpdateAsync(attempt, cancellationToken);
                return Result.Success();
            }

            RecordFailure(attempt, now, sendResult.Error?.Code);
            await store.UpdateAsync(attempt, cancellationToken);
            logger.LogWarning(
                "Notification attempt {AttemptId} for tenant {TenantId} moved to {State} after error code {ErrorCode}.",
                attempt.Id,
                attempt.TenantId,
                attempt.State,
                attempt.LastErrorCode);

            return sendResult;
        }

        private void RecordFailure(NotificationAttempt attempt, DateTimeOffset now, string? errorCode)
        {
            var code = string.IsNullOrWhiteSpace(errorCode) ? NotificationErrors.SendFailedCode : errorCode;
            var delay = retryOptions.GetDelayAfter(attempt.Attempts + 1);
            metrics.NotificationFailed(attempt.Kind);

            if (delay is null)
            {
                attempt.MarkAbandoned(now, code);
                return;
            }

            attempt.MarkFailed(now, code, now.Add(delay.Value));
        }
    }
}
