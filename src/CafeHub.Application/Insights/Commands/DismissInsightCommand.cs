using System.Globalization;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Insights.Contracts;
using CafeHub.Application.Insights.DTOs;

namespace CafeHub.Application.Insights.Commands
{
    public sealed record DismissInsightCommand(Guid Id) : ICommand<DismissInsightResponse>, ITenantTransactionalCommand;

    public sealed class DismissInsightCommandHandler(
        IAiInsightStore store,
        ITenantAuditWriter auditWriter,
        IInsightChangeQueue? insightChanges,
        ICurrentTenantUser currentUser,
        TimeProvider timeProvider)
        : ICommandHandler<DismissInsightCommand, DismissInsightResponse>
    {
        public async Task<Result<DismissInsightResponse>> Handle(
            DismissInsightCommand command,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var scope = TenantBranchScope.Resolve(currentUser.AccountAccess);
            if (scope.IsFailure)
            {
                return Result.Failure<DismissInsightResponse>(scope.Error!);
            }

            var userId = currentUser.UserId;
            if (!currentUser.IsAuthenticated || userId is null || userId == Guid.Empty)
            {
                return Result.Failure<DismissInsightResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            var isOwner = currentUser.AccountAccess is { IsStaff: false };
            var now = timeProvider.GetUtcNow();
            var dismissal = await store.DismissAsync(
                command.Id,
                scope.Value,
                isOwner,
                userId.Value,
                now,
                cancellationToken);
            if (!dismissal.Found)
            {
                return Result.Failure<DismissInsightResponse>(InsightsErrors.NotFound());
            }

            if (!dismissal.AlreadyDismissed)
            {
                var auditResult = await auditWriter.WriteAsync(new TenantAuditEntry
                {
                    Action = "ai.insight.dismissed",
                    TargetType = "ai_insight_cards",
                    TargetId = command.Id,
                    ActorUserId = userId,
                    Changes = TenantAuditChanges.Create(
                    [
                        Field("CardKey", dismissal.CardKey),
                        Field("Status", "Dismissed"),
                        Field("BranchId", dismissal.BranchId?.ToString("D", CultureInfo.InvariantCulture) ?? string.Empty),
                    ]),
                }, cancellationToken);
                if (auditResult.IsFailure)
                {
                    return Result.Failure<DismissInsightResponse>(auditResult.Error!);
                }

                insightChanges?.Enqueue(
                    new InsightCardsChange(
                        null,
                        [new AiInsightChangedCard(command.Id, dismissal.BranchId)],
                        now));
            }

            return Result.Success(new DismissInsightResponse(command.Id, "Dismissed"));
        }

        private static TenantAuditChanges.FieldChange Field(string name, string value) =>
            new(name, null, value, BeforePresent: false);
    }
}
