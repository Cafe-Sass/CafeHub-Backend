using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;

namespace CafeHub.Application.Notifications
{
    public interface INotificationAttemptStore
    {
        Task<NotificationAttempt?> FindByDedupeKeyAsync(
            string dedupeKey,
            CancellationToken cancellationToken);

        Task<Result> AddAsync(NotificationAttempt attempt, CancellationToken cancellationToken);

        Task UpdateAsync(NotificationAttempt attempt, CancellationToken cancellationToken);

        Task<Result<NotificationAttempt?>> TryClaimNextDueAsync(
            string workerId,
            DateTimeOffset now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken);

        Task<OffsetPage<NotificationAttemptListItem>> ListAsync(
            NotificationAttemptState? state,
            int page,
            int pageSize,
            bool includeTotalCount,
            CancellationToken cancellationToken);
    }
}
