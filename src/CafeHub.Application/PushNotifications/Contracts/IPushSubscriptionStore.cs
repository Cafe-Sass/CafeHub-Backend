namespace CafeHub.Application.PushNotifications.Contracts
{
    public interface IPushSubscriptionStore
    {
        Task<Guid> UpsertAsync(
            Guid userId,
            string endpoint,
            string p256dh,
            string auth,
            DateTimeOffset? expiresAt,
            DateTimeOffset now,
            CancellationToken cancellationToken);

        Task<bool> DeleteOwnAsync(Guid id, Guid userId, CancellationToken cancellationToken);

        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

        Task<IReadOnlyList<PushDeliverySubscription>> ListDeliverableAsync(
            Guid branchId,
            IReadOnlyList<Guid> stationIds,
            bool hasUnroutedItems,
            DateTimeOffset now,
            CancellationToken cancellationToken);
    }

    public sealed record PushDeliverySubscription(
        Guid Id,
        string Endpoint,
        string P256dh,
        string Auth);
}
