using System.Globalization;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Audit;
using CafeHub.Application.Insights.Contracts;

namespace CafeHub.Application.Insights.Commands
{
    public sealed class IngestAiInsightsCommandHandler(
        IAiInsightStore store,
        ITenantAuditWriter auditWriter,
        IInsightChangeQueue? insightChanges,
        TimeProvider timeProvider)
        : ICommandHandler<IngestAiInsightsCommand, AiInsightIngestResponse>
    {
        public async Task<Result<AiInsightIngestResponse>> Handle(
            IngestAiInsightsCommand command,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var now = timeProvider.GetUtcNow();
            var cards = command.Cards ?? [];
            var branchErrors = await ResolveBranchErrorsAsync(cards, cancellationToken);
            if (branchErrors.Count > 0)
            {
                return Result.Failure<AiInsightIngestResponse>(ValidationError.Create(branchErrors));
            }

            var defaultValidUntil = now.AddHours(24);
            var maximumValidUntil = now.AddDays(30);
            var validUntil = command.ValidUntil is { } requested && requested > now
                ? requested > maximumValidUntil
                    ? maximumValidUntil
                    : requested
                : defaultValidUntil;
            var data = new AiInsightIngestData(
                command.RunId!.Trim(),
                cards
                    .Select(card => new AiInsightCardData(
                        card.CardKey!.Trim(),
                        card.BranchId,
                        card.Title!.Trim(),
                        card.Observation!.Trim(),
                        card.WhyItMatters!.Trim(),
                        card.SuggestedAction!.Trim(),
                        card.Evidence!
                            .Select(evidence => new AiInsightEvidence(evidence.Key!.Trim(), evidence.Value!.Value))
                            .ToArray(),
                        InsightCardFields.NormalizeEvidenceStrength(card.EvidenceStrength)!,
                        InsightCardFields.NormalizeSeverity(card.Severity)!,
                        card.Link!.Trim(),
                        validUntil))
                    .ToArray());

            var outcome = await store.IngestAsync(data, now, cancellationToken);
            if (!outcome.IsReplay)
            {
                var auditResult = await auditWriter.WriteAsync(new TenantAuditEntry
                {
                    Action = "ai.insights.ingested",
                    TargetType = "ai_insight_runs",
                    TargetId = outcome.RunEntityId,
                    ActorUserId = null,
                    SystemActor = true,
                    Changes = TenantAuditChanges.Create(
                    [
                        Field("RunId", outcome.RunId),
                        Field("ServiceKeyId", command.ServiceKeyId.ToString("D", CultureInfo.InvariantCulture)),
                        Field("Received", outcome.Received.ToString(CultureInfo.InvariantCulture)),
                        Field("Created", outcome.Created.ToString(CultureInfo.InvariantCulture)),
                        Field("Updated", outcome.Updated.ToString(CultureInfo.InvariantCulture)),
                        Field("SkippedDismissed", outcome.SkippedDismissed.ToString(CultureInfo.InvariantCulture)),
                        Field("Expired", outcome.Expired.ToString(CultureInfo.InvariantCulture)),
                        Field(
                            "CardIds",
                            string.Join(',', outcome.ChangedCards.Select(card => card.Id.ToString("D")))),
                    ]),
                }, cancellationToken);
                if (auditResult.IsFailure)
                {
                    return Result.Failure<AiInsightIngestResponse>(auditResult.Error!);
                }

                if (outcome.ChangedCards.Count > 0)
                {
                    insightChanges?.Enqueue(
                        new InsightCardsChange(outcome.RunId, outcome.ChangedCards, now));
                }
            }

            return Result.Success(new AiInsightIngestResponse(
                outcome.RunId,
                outcome.Received,
                outcome.Created,
                outcome.Updated,
                outcome.SkippedDismissed,
                outcome.Expired));
        }

        private static TenantAuditChanges.FieldChange Field(string name, string value) =>
            new(name, null, value, BeforePresent: false);

        private async Task<List<FieldError>> ResolveBranchErrorsAsync(
            IReadOnlyList<AiInsightCardInput> cards,
            CancellationToken cancellationToken)
        {
            var errors = new List<FieldError>();
            if (!cards.Any(card => card.BranchId is not null))
            {
                return errors;
            }

            var existing = (await store.ListBranchIdsAsync(cancellationToken)).ToHashSet();
            for (var index = 0; index < cards.Count; index++)
            {
                if (cards[index].BranchId is { } branchId && !existing.Contains(branchId))
                {
                    errors.Add(new FieldError($"Cards[{index}].BranchId", "The branch was not found."));
                }
            }

            return errors;
        }
    }
}
