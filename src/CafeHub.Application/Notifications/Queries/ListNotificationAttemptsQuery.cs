using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;

namespace CafeHub.Application.Notifications.Queries
{
    public sealed record ListNotificationAttemptsQuery : IQuery<OffsetPage<NotificationAttemptListItem>>
    {
        public NotificationAttemptState? State { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }

        public bool IncludeTotalCount { get; init; }
    }
}
