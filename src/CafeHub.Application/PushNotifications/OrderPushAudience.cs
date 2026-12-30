namespace CafeHub.Application.PushNotifications
{
    public sealed record PushRecipientCandidate(
        Guid UserId,
        bool IsOwner,
        IReadOnlyList<Guid>? VisibleStationIds);

    public static class OrderPushAudience
    {
        public static IReadOnlyList<Guid> Resolve(
            IReadOnlyList<PushRecipientCandidate> candidates,
            IReadOnlyList<Guid> orderStationIds,
            bool hasUnroutedItems)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            ArgumentNullException.ThrowIfNull(orderStationIds);

            if (candidates.Count == 0)
            {
                return [];
            }

            var routed = orderStationIds.ToHashSet();
            return [.. candidates
                .Where(candidate => candidate.IsOwner
                    || candidate.VisibleStationIds is null
                    || hasUnroutedItems
                    || candidate.VisibleStationIds.Any(routed.Contains))
                .Select(candidate => candidate.UserId)
                .Distinct()];
        }
    }
}
