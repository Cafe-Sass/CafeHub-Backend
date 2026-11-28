using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Notifications;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;

namespace CafeHub.UnitTests.Notifications.Application
{
    internal sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;

        public void Advance(TimeSpan span) => Now = Now.Add(span);
    }

    internal sealed class ScriptedNotificationSender : INotificationSender
    {
        private readonly Queue<Func<Result>> outcomes = new();

        public List<NotificationMessage> Messages { get; } = [];

        public void SucceedNext() => outcomes.Enqueue(Result.Success);

        public void FailNext(string code = NotificationErrors.SendFailedCode) =>
            outcomes.Enqueue(() => Result.Failure(Error.Failure(code, "The notification could not be delivered.")));

        public void ThrowNext(Exception exception) => outcomes.Enqueue(() => throw exception);

        public Task<Result> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            var outcome = outcomes.Count > 0 ? outcomes.Dequeue() : Result.Success;
            return Task.FromResult(outcome());
        }
    }

    internal sealed class InMemoryNotificationAttemptStore : INotificationAttemptStore
    {
        public List<NotificationAttempt> Attempts { get; } = [];

        public int AddCount { get; private set; }

        public NotificationAttemptState? LastListState { get; private set; }

        public (int Page, int PageSize) LastPageRequest { get; private set; }

        public Task<NotificationAttempt?> FindByDedupeKeyAsync(
            string dedupeKey,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Attempts.FirstOrDefault(attempt => attempt.DedupeKey == dedupeKey));
        }

        public Task<Result> AddAsync(NotificationAttempt attempt, CancellationToken cancellationToken)
        {
            AddCount++;
            Attempts.Add(attempt);
            return Task.FromResult(Result.Success());
        }

        public Task UpdateAsync(NotificationAttempt attempt, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<Result<NotificationAttempt?>> TryClaimNextDueAsync(
            string workerId,
            DateTimeOffset now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            var due = Attempts
                .Where(attempt => attempt.State == NotificationAttemptState.Failed
                    && attempt.NextRetryAt is not null
                    && attempt.NextRetryAt <= now)
                .OrderBy(attempt => attempt.NextRetryAt)
                .FirstOrDefault();

            return Task.FromResult(Result.Success(due));
        }

        public Task<OffsetPage<NotificationAttemptListItem>> ListAsync(
            NotificationAttemptState? state,
            int page,
            int pageSize,
            bool includeTotalCount,
            CancellationToken cancellationToken)
        {
            LastListState = state;
            LastPageRequest = (page, pageSize);

            var filtered = state is { } requested
                ? Attempts.Where(attempt => attempt.State == requested)
                : Attempts.Where(attempt => attempt.State == NotificationAttemptState.Failed
                    || attempt.State == NotificationAttemptState.Abandoned);

            var ordered = filtered.OrderByDescending(attempt => attempt.CreatedAt).ToArray();
            var items = ordered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(attempt => new NotificationAttemptListItem(
                    attempt.Id,
                    attempt.Kind,
                    attempt.TenantId,
                    attempt.DedupeKey,
                    attempt.State,
                    attempt.Attempts,
                    attempt.LastErrorCode,
                    attempt.NextRetryAt,
                    attempt.SentAt,
                    attempt.CreatedAt,
                    attempt.UpdatedAt))
                .ToArray();

            return Task.FromResult(OffsetPage<NotificationAttemptListItem>.Create(
                items,
                page,
                pageSize,
                includeTotalCount ? ordered.Length : null));
        }
    }
}
