using CafeHub.Application.Insights.Contracts;
using CafeHub.Application.Tenancy;
using Microsoft.AspNetCore.SignalR;

namespace CafeHub.WebApi.Hubs
{
    public sealed record InsightCardsChangedEvent(
        string? RunId,
        IReadOnlyList<Guid> CardIds,
        DateTimeOffset ChangedAt);

    public sealed class SignalRInsightChangePublisher(
        IHubContext<InsightsHub> hubContext,
        ITenantContextAccessor tenantContextAccessor) : IInsightChangePublisher
    {
        public const string EventName = "InsightCardsChanged";

        public async Task PublishAsync(InsightCardsChange change, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(change);

            var tenantId = tenantContextAccessor.GetRequired().TenantId;
            var ownerCardIds = change.Cards.Select(card => card.Id).Distinct().ToList();
            if (ownerCardIds.Count > 0)
            {
                await hubContext.Clients.Group(InsightsHubGroups.Owner(tenantId))
                    .SendAsync(
                        EventName,
                        new InsightCardsChangedEvent(change.RunId, ownerCardIds, change.ChangedAt),
                        cancellationToken);
            }

            foreach (var branchGroup in change.Cards
                .Where(card => card.BranchId is not null)
                .GroupBy(card => card.BranchId!.Value))
            {
                var cardIds = branchGroup.Select(card => card.Id).Distinct().ToList();
                await hubContext.Clients.Group(InsightsHubGroups.Branch(tenantId, branchGroup.Key))
                    .SendAsync(
                        EventName,
                        new InsightCardsChangedEvent(change.RunId, cardIds, change.ChangedAt),
                        cancellationToken);
            }
        }
    }
}
