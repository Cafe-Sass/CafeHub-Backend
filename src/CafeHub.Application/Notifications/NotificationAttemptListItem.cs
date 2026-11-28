using CafeHub.Domain.Notifications;

namespace CafeHub.Application.Notifications
{
    public sealed record NotificationAttemptListItem(
        Guid Id,
        string Kind,
        Guid TenantId,
        string DedupeKey,
        NotificationAttemptState State,
        int Attempts,
        string? LastErrorCode,
        DateTimeOffset? NextRetryAt,
        DateTimeOffset? SentAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);
}
