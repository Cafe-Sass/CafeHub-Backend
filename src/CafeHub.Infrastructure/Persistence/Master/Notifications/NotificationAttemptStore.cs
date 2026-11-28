using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Notifications;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CafeHub.Infrastructure.Persistence.Master.Notifications
{
    internal sealed class NotificationAttemptStore(MasterDbContext context) : INotificationAttemptStore
    {
        public Task<NotificationAttempt?> FindByDedupeKeyAsync(
            string dedupeKey,
            CancellationToken cancellationToken)
        {
            return context.NotificationAttempts
                .FirstOrDefaultAsync(attempt => attempt.DedupeKey == dedupeKey, cancellationToken);
        }

        public async Task<Result> AddAsync(NotificationAttempt attempt, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(attempt);

            context.NotificationAttempts.Add(attempt);

            try
            {
                await context.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception))
            {
                context.Entry(attempt).State = EntityState.Detached;
                return Result.Failure(NotificationErrors.AlreadyRecorded());
            }
        }

        public Task UpdateAsync(NotificationAttempt attempt, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(attempt);

            return context.SaveChangesAsync(cancellationToken);
        }

        public async Task<Result<NotificationAttempt?>> TryClaimNextDueAsync(
            string workerId,
            DateTimeOffset now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(workerId))
            {
                return Result.Failure<NotificationAttempt?>(NotificationErrors.InvalidWorkerId());
            }

            if (leaseDuration <= TimeSpan.Zero)
            {
                return Result.Failure<NotificationAttempt?>(NotificationErrors.InvalidLeaseDuration());
            }

            var leaseExpiry = now.Add(leaseDuration);

            var sql = """
                UPDATE notification_attempts
                SET lease_expires_at = @leaseExpiry,
                    leased_by = @workerId,
                    updated_at = @now
                WHERE id = (
                    SELECT id FROM notification_attempts
                    WHERE state = 'Failed'
                      AND next_retry_at <= @now
                      AND (lease_expires_at IS NULL OR lease_expires_at <= @now)
                    ORDER BY next_retry_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                )
                RETURNING id AS "Id"
                """;

            var claimedRows = await context.Database
                .SqlQueryRaw<ClaimedAttemptRow>(
                    sql,
                    new NpgsqlParameter("leaseExpiry", leaseExpiry),
                    new NpgsqlParameter("workerId", workerId),
                    new NpgsqlParameter("now", now))
                .ToListAsync(cancellationToken);

            var claimedRow = claimedRows.FirstOrDefault();
            if (claimedRow is null)
            {
                return Result.Success<NotificationAttempt?>(null);
            }

            var attempt = await context.NotificationAttempts
                .FirstOrDefaultAsync(candidate => candidate.Id == claimedRow.Id, cancellationToken);

            return Result.Success(attempt);
        }

        public async Task<OffsetPage<NotificationAttemptListItem>> ListAsync(
            NotificationAttemptState? state,
            int page,
            int pageSize,
            bool includeTotalCount,
            CancellationToken cancellationToken)
        {
            var attempts = context.NotificationAttempts.AsNoTracking();
            var filtered = state is { } requestedState
                ? attempts.Where(attempt => attempt.State == requestedState)
                : attempts.Where(attempt =>
                    attempt.State == NotificationAttemptState.Failed
                    || attempt.State == NotificationAttemptState.Abandoned);

            int? totalCount = includeTotalCount
                ? await filtered.CountAsync(cancellationToken)
                : null;

            var rows = await filtered
                .OrderByDescending(attempt => attempt.CreatedAt)
                .ThenByDescending(attempt => attempt.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize + 1)
                .ToListAsync(cancellationToken);

            return OffsetPage<NotificationAttemptListItem>.Create(
                rows.Select(attempt => new NotificationAttemptListItem(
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
                    .ToArray(),
                page,
                pageSize,
                totalCount);
        }

        private static bool IsUniqueViolation(DbUpdateException exception)
        {
            return exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
        }

        private sealed record ClaimedAttemptRow(Guid Id);
    }
}
