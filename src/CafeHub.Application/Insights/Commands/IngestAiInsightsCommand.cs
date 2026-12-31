using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Ai.DTOs;
using FluentValidation;

namespace CafeHub.Application.Insights.Commands
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record AiInsightEvidenceInput
    {
        public string? Key { get; init; }

        public decimal? Value { get; init; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record AiInsightCardInput
    {
        public string? CardKey { get; init; }

        public Guid? BranchId { get; init; }

        public string? Title { get; init; }

        public string? Observation { get; init; }

        public string? WhyItMatters { get; init; }

        public string? SuggestedAction { get; init; }

        public IReadOnlyList<AiInsightEvidenceInput>? Evidence { get; init; }

        public string? EvidenceStrength { get; init; }

        public string? Severity { get; init; }

        public string? Link { get; init; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record IngestAiInsightsCommand : ICommand<AiInsightIngestResponse>, ITenantTransactionalCommand, ISensitiveRequest
    {
        public string? RunId { get; init; }

        public DateTimeOffset? ValidUntil { get; init; }

        public IReadOnlyList<AiInsightCardInput>? Cards { get; init; }

        [JsonIgnore]
        public Guid ServiceKeyId { get; init; }
    }

    public sealed class IngestAiInsightsCommandValidator : AbstractValidator<IngestAiInsightsCommand>
    {
        public const int MaximumCards = 20;
        public const int MaximumEvidenceRows = 10;
        public const int MaximumRunIdLength = 64;
        public const int MaximumCardKeyLength = 64;
        public const int MaximumTitleLength = 160;
        public const int MaximumObservationLength = 1000;
        public const int MaximumWhyItMattersLength = 600;
        public const int MaximumSuggestedActionLength = 600;
        public const int MaximumEvidenceKeyLength = 64;

        private static readonly Regex CardKeyPattern = new(
            "^[a-z0-9._-]{1,64}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly TimeProvider timeProvider;

        public IngestAiInsightsCommandValidator(TimeProvider timeProvider)
        {
            this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

            RuleFor(command => command.RunId)
                .Must(runId => IsValidText(runId, MaximumRunIdLength))
                .WithMessage($"The runId is required and must be 1 to {MaximumRunIdLength} characters without control characters.");

            RuleFor(command => command.ValidUntil)
                .Must(validUntil => validUntil is null || validUntil.Value > timeProvider.GetUtcNow())
                .WithMessage("The validUntil must be in the future.");

            RuleFor(command => command.Cards)
                .Must(cards => cards is null || cards.Count <= MaximumCards)
                .WithMessage($"A run can contain at most {MaximumCards} cards.");

            RuleFor(command => command.Cards)
                .Must(cards => cards is null || cards.All(card => card is not null))
                .WithMessage("Cards cannot contain null entries.");

            RuleFor(command => command.Cards)
                .Must(HaveDistinctCardKeys)
                .WithMessage("Each cardKey must be unique within a run.");

            RuleForEach(command => command.Cards)
                .ChildRules(card =>
                {
                    card.RuleFor(item => item.CardKey)
                        .Must(BeValidCardKey)
                        .WithMessage($"The cardKey must be 1 to {MaximumCardKeyLength} lowercase letters, digits, '.', '_' or '-'.");

                    card.RuleFor(item => item.BranchId)
                        .Must(branchId => branchId is null || branchId != Guid.Empty)
                        .WithMessage("The branch id cannot be empty.");

                    card.RuleFor(item => item.Title)
                        .Must(title => IsValidText(title, MaximumTitleLength))
                        .WithMessage($"The title is required and must be at most {MaximumTitleLength} characters without control characters.");

                    card.RuleFor(item => item.Observation)
                        .Must(observation => IsValidText(observation, MaximumObservationLength))
                        .WithMessage($"The observation is required and must be at most {MaximumObservationLength} characters without control characters.");

                    card.RuleFor(item => item.WhyItMatters)
                        .Must(text => IsValidText(text, MaximumWhyItMattersLength))
                        .WithMessage($"The whyItMatters is required and must be at most {MaximumWhyItMattersLength} characters without control characters.");

                    card.RuleFor(item => item.SuggestedAction)
                        .Must(text => IsValidText(text, MaximumSuggestedActionLength))
                        .WithMessage($"The suggestedAction is required and must be at most {MaximumSuggestedActionLength} characters without control characters.");

                    card.RuleFor(item => item.Evidence)
                        .NotNull()
                        .WithMessage("The evidence is required.")
                        .Must(evidence => evidence is not null
                            && evidence.Count is >= 1 and <= MaximumEvidenceRows
                            && evidence.All(row => row is not null))
                        .WithMessage($"The evidence must contain between 1 and {MaximumEvidenceRows} rows.");

                    card.RuleForEach(item => item.Evidence)
                        .ChildRules(evidence =>
                        {
                            evidence.RuleFor(item => item.Key)
                                .Must(key => IsValidText(key, MaximumEvidenceKeyLength))
                                .WithMessage($"The evidence key is required and must be at most {MaximumEvidenceKeyLength} characters without control characters.");

                            evidence.RuleFor(item => item.Value)
                                .NotNull()
                                .WithMessage("The evidence value is required.");
                        });

                    card.RuleFor(item => item.EvidenceStrength)
                        .Must(strength => InsightCardFields.NormalizeEvidenceStrength(strength) is not null)
                        .WithMessage("The evidenceStrength must be Low, Medium, or High.");

                    card.RuleFor(item => item.Severity)
                        .Must(severity => InsightCardFields.NormalizeSeverity(severity) is not null)
                        .WithMessage("The severity must be Low, Medium, High, or Critical.");

                    card.RuleFor(item => item.Link)
                        .Must(link => InsightsLinkTargets.IsAllowed(link?.Trim()))
                        .WithMessage("The link is not one of the allowed insight link tokens.");
                });
        }

        private static bool BeValidCardKey(string? key)
        {
            if (key is null)
            {
                return false;
            }

            var trimmed = key.Trim();
            return trimmed.Length is >= 1 and <= MaximumCardKeyLength && CardKeyPattern.IsMatch(trimmed);
        }

        private static bool HaveDistinctCardKeys(IReadOnlyList<AiInsightCardInput>? cards)
        {
            if (cards is null)
            {
                return true;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            return cards.All(card => card?.CardKey is not { } key || seen.Add(key.Trim()));
        }

        private static bool IsValidText(string? value, int maximumLength)
        {
            if (value is null)
            {
                return false;
            }

            var trimmed = value.Trim();
            return trimmed.Length >= 1
                && trimmed.Length <= maximumLength
                && !trimmed.Any(character => char.IsControl(character) && character != '\n');
        }
    }
}
