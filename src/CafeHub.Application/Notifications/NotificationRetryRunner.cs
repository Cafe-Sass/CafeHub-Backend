using CafeHub.Application.Abstractions.Metrics;
using CafeHub.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Notifications
{
    public sealed class NotificationRetryRunner(
        INotificationAttemptStore store,
        INotificationSender sender,
        NotificationRetryOptions retryOptions,
        TimeProvider timeProvider,
        ILogger<NotificationRetryRunner> logger,
        IApplicationMetrics metrics)
    {
        public async Task RunOnceAsync(
            string workerId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            var now = timeProvider.GetUtcNow();
            var claim = await store.TryClaimNextDueAsync(workerId, now, leaseDuration, cancellationToken);
            if (claim.IsFailure)
            {
                logger.LogError(
                    "Failed to claim a due notification attempt: {ErrorCode}",
                    claim.Error!.Code);
                return;
            }

            var attempt = claim.Value;
            if (attempt is null)
            {
                return;
            }

            if (!TryBuildMessage(attempt, out var message))
            {
                attempt.MarkAbandoned(timeProvider.GetUtcNow(), NotificationErrors.UnsupportedKindCode);
                await store.UpdateAsync(attempt, cancellationToken);
                logger.LogWarning(
                    "Notification attempt {AttemptId} was abandoned because its recorded kind is not supported.",
                    attempt.Id);
                return;
            }

            SendOutcome outcome;
            try
            {
                var result = await sender.SendAsync(message, cancellationToken);
                outcome = result.IsSuccess
                    ? new SendOutcome(true, null)
                    : new SendOutcome(false, result.Error?.Code);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Notification retry {AttemptId} failed before the provider answered.",
                    attempt.Id);
                outcome = new SendOutcome(false, NotificationErrors.SendFailedCode);
            }

            var recordedAt = timeProvider.GetUtcNow();
            if (outcome.Succeeded)
            {
                attempt.MarkSent(recordedAt);
                await store.UpdateAsync(attempt, cancellationToken);
                return;
            }

            var code = string.IsNullOrWhiteSpace(outcome.ErrorCode)
                ? NotificationErrors.SendFailedCode
                : outcome.ErrorCode;
            var delay = retryOptions.GetDelayAfter(attempt.Attempts + 1);
            if (delay is null)
            {
                attempt.MarkAbandoned(recordedAt, code);
            }
            else
            {
                attempt.MarkFailed(recordedAt, code, recordedAt.Add(delay.Value));
            }

            await store.UpdateAsync(attempt, cancellationToken);
            metrics.NotificationFailed(attempt.Kind);
            logger.LogWarning(
                "Notification retry {AttemptId} for tenant {TenantId} moved to {State} after error code {ErrorCode}.",
                attempt.Id,
                attempt.TenantId,
                attempt.State,
                attempt.LastErrorCode);
        }

        private static bool TryBuildMessage(NotificationAttempt attempt, out NotificationMessage message)
        {
            message = null!;

            if (!Enum.TryParse<NotificationKind>(attempt.Kind, ignoreCase: false, out var kind)
                || !Enum.IsDefined(kind))
            {
                return false;
            }

            try
            {
                message = new NotificationMessage(
                    kind,
                    attempt.TenantId,
                    attempt.RecipientEmail,
                    attempt.TemplateKey,
                    attempt.Values);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private readonly record struct SendOutcome(bool Succeeded, string? ErrorCode);
    }
}
