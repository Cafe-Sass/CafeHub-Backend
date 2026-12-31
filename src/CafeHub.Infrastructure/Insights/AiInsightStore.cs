using System.Text.Json;
using CafeHub.Application.Insights;
using CafeHub.Application.Insights.Contracts;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Insights
{
    internal sealed class AiInsightStore(TenantDbContext context) : IAiInsightStore
    {
        private static readonly JsonSerializerOptions EvidenceJsonOptions =
            new(JsonSerializerDefaults.Web);

        public async Task<IReadOnlyList<Guid>> ListBranchIdsAsync(CancellationToken cancellationToken) =>
            await context.Branches
                .AsNoTracking()
                .Select(branch => branch.Id)
                .ToListAsync(cancellationToken);

        public async Task<AiInsightIngestOutcome> IngestAsync(
            AiInsightIngestData data,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(data);

            var keys = data.Cards
                .Select(card => card.CardKey)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();
            await AcquireLockAsync($"insight-run:{data.RunId}", cancellationToken);
            foreach (var key in keys)
            {
                await AcquireLockAsync($"insight-card:{key}", cancellationToken);
            }

            var existingRun = await context.AiInsightRuns
                .AsNoTracking()
                .FirstOrDefaultAsync(run => run.RunId == data.RunId, cancellationToken);
            if (existingRun is not null)
            {
                return Replay(existingRun);
            }

            var existingCards = keys.Length == 0
                ? []
                : await context.AiInsightCards
                    .Where(card => keys.Contains(card.CardKey))
                    .ToListAsync(cancellationToken);
            var byKey = existingCards.ToDictionary(card => card.CardKey, StringComparer.Ordinal);

            var created = 0;
            var updated = 0;
            var skippedDismissed = 0;
            var expired = 0;
            var changed = new List<AiInsightChangedCard>();
            foreach (var input in data.Cards)
            {
                var evidence = JsonSerializer.Serialize(input.Evidence, EvidenceJsonOptions);
                if (byKey.TryGetValue(input.CardKey, out var card))
                {
                    if (card.Status == AiInsightCardStatus.Dismissed)
                    {
                        skippedDismissed++;
                        continue;
                    }

                    var wasExpired = card.HasExpired(now);
                    card.Replace(
                        input.BranchId,
                        input.Title,
                        input.Observation,
                        input.WhyItMatters,
                        input.SuggestedAction,
                        evidence,
                        input.EvidenceStrength,
                        input.Severity,
                        input.LinkTarget,
                        input.ValidUntil,
                        data.RunId,
                        now);
                    if (wasExpired)
                    {
                        expired++;
                    }
                    else
                    {
                        updated++;
                    }

                    changed.Add(new AiInsightChangedCard(card.Id, card.BranchId));
                }
                else
                {
                    card = AiInsightCard.Create(
                        Guid.CreateVersion7(),
                        input.CardKey,
                        input.BranchId,
                        input.Title,
                        input.Observation,
                        input.WhyItMatters,
                        input.SuggestedAction,
                        evidence,
                        input.EvidenceStrength,
                        input.Severity,
                        input.LinkTarget,
                        input.ValidUntil,
                        data.RunId,
                        now);
                    context.AiInsightCards.Add(card);
                    byKey[input.CardKey] = card;
                    created++;
                    changed.Add(new AiInsightChangedCard(card.Id, card.BranchId));
                }
            }

            var run = AiInsightRun.Create(
                Guid.CreateVersion7(),
                data.RunId,
                now,
                data.Cards.Count,
                created,
                updated,
                skippedDismissed,
                expired);
            context.AiInsightRuns.Add(run);

            return new AiInsightIngestOutcome(
                run.Id,
                data.RunId,
                run.Received,
                run.Created,
                run.Updated,
                run.SkippedDismissed,
                run.Expired,
                changed,
                IsReplay: false);
        }

        public async Task<IReadOnlyList<StoredAiInsightCard>> ListActiveAsync(
            Guid? scopeBranchId,
            bool isOwner,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var query = context.AiInsightCards
                .AsNoTracking()
                .Where(card => card.Status == AiInsightCardStatus.Open && card.ValidUntil > now);
            if (!isOwner)
            {
                if (scopeBranchId is not { } staffBranchId)
                {
                    return [];
                }

                query = query.Where(card => card.BranchId == staffBranchId);
            }
            else if (scopeBranchId is { } branchId)
            {
                query = query.Where(card => card.BranchId == branchId || card.BranchId == null);
            }

            var cards = await query
                .OrderByDescending(card => card.UpdatedAt)
                .ThenBy(card => card.Id)
                .ToListAsync(cancellationToken);

            return cards
                .Select(card => new StoredAiInsightCard(
                    card.Id,
                    card.CardKey,
                    card.BranchId,
                    card.Title,
                    card.Observation,
                    card.WhyItMatters,
                    card.SuggestedAction,
                    DeserializeEvidence(card.Evidence),
                    card.EvidenceStrength,
                    card.Severity,
                    card.LinkTarget,
                    card.Status.ToString(),
                    card.ValidUntil,
                    card.UpdatedAt))
                .ToList();
        }

        public async Task<AiInsightDismissal> DismissAsync(
            Guid id,
            Guid? scopeBranchId,
            bool isOwner,
            Guid userId,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var card = await context.AiInsightCards
                .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
            if (card is null)
            {
                return new AiInsightDismissal(false, false, null, string.Empty);
            }

            var visible = isOwner
                || (scopeBranchId is { } staffBranchId && card.BranchId == staffBranchId);
            if (!visible)
            {
                return new AiInsightDismissal(false, false, null, string.Empty);
            }

            if (card.Status == AiInsightCardStatus.Dismissed)
            {
                return new AiInsightDismissal(true, true, card.BranchId, card.CardKey);
            }

            if (card.HasExpired(now))
            {
                return new AiInsightDismissal(false, false, null, string.Empty);
            }

            card.Dismiss(userId, now);
            return new AiInsightDismissal(true, false, card.BranchId, card.CardKey);
        }

        private async Task AcquireLockAsync(string key, CancellationToken cancellationToken) =>
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
                cancellationToken);

        private static AiInsightIngestOutcome Replay(AiInsightRun run) =>
            new(
                run.Id,
                run.RunId,
                run.Received,
                run.Created,
                run.Updated,
                run.SkippedDismissed,
                run.Expired,
                [],
                IsReplay: true);

        private static IReadOnlyList<AiInsightEvidence> DeserializeEvidence(string evidence)
        {
            try
            {
                return JsonSerializer.Deserialize<List<AiInsightEvidence>>(evidence, EvidenceJsonOptions) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }
    }
}
