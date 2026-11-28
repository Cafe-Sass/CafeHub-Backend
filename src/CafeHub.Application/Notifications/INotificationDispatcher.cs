using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Notifications
{
    public interface INotificationDispatcher
    {
        Task<Result> DispatchAsync(
            NotificationMessage message,
            string dedupeKey,
            CancellationToken cancellationToken);
    }
}
