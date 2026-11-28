using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;

namespace CafeHub.Application.Notifications.Queries
{
    public sealed class ListNotificationAttemptsQueryHandler(
        INotificationAttemptStore store,
        PaginationOptions paginationOptions)
        : IQueryHandler<ListNotificationAttemptsQuery, OffsetPage<NotificationAttemptListItem>>
    {
        public async Task<Result<OffsetPage<NotificationAttemptListItem>>> Handle(
            ListNotificationAttemptsQuery query,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(query);

            var pageSize = paginationOptions.ResolvePageSize(query.PageSize);
            var page = await store.ListAsync(
                query.State,
                query.Page,
                pageSize,
                query.IncludeTotalCount,
                cancellationToken);

            return Result.Success(page);
        }
    }
}
