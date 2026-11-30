using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Plans.Commands;
using CafeHub.Application.Plans.DTOs;
using CafeHub.Application.Plans.Queries;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedPlansStep(ISeedScopeFactory scopes, SeedRunState state) : ISeedStep
    {
        public string Name => "platform-plans";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
        {
            var plans = await SendAsync(
                new ListPlansQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (plans.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(plans.Error!);
            }

            var nagma = await EnsurePlanAsync(plans.Value.Items, SeedDemoData.NagmaPlan, cancellationToken);
            if (nagma.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(nagma.Error!);
            }

            var qamar = await EnsurePlanAsync(plans.Value.Items, SeedDemoData.QamarPlan, cancellationToken);
            if (qamar.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(qamar.Error!);
            }

            state.NagmaPlanVersionId = nagma.Value.PlanVersionId;
            state.QamarPlanVersionId = qamar.Value.PlanVersionId;

            return Result.Success(
                nagma.Value.Created || qamar.Value.Created
                    ? SeedStepOutcome.Created()
                    : SeedStepOutcome.Exists());
        }

        private async Task<Result<PlanEnsured>> EnsurePlanAsync(
            IReadOnlyList<PlanResponse> plans,
            SeedPlanDefinition definition,
            CancellationToken cancellationToken)
        {
            var existing = plans.FirstOrDefault(
                plan => string.Equals(plan.Key, definition.Key, StringComparison.Ordinal));

            if (existing is not null)
            {
                if (existing.Versions.Count > 0)
                {
                    return Result.Success(new PlanEnsured(existing.Versions[0].PlanVersionId, false));
                }

                return await CreateVersionAsync(existing.Id, definition, cancellationToken);
            }

            var created = await SendAsync(
                new CreatePlanCommand(definition.Key, definition.Name, true),
                cancellationToken);
            if (created.IsFailure)
            {
                return Result.Failure<PlanEnsured>(created.Error!);
            }

            return await CreateVersionAsync(created.Value.Id, definition, cancellationToken);
        }

        private async Task<Result<PlanEnsured>> CreateVersionAsync(
            Guid planId,
            SeedPlanDefinition definition,
            CancellationToken cancellationToken)
        {
            var version = await SendAsync(
                new CreatePlanVersionCommand(
                    planId,
                    definition.Price,
                    definition.Currency,
                    definition.Period,
                    definition.Entitlements),
                cancellationToken);
            if (version.IsFailure)
            {
                return Result.Failure<PlanEnsured>(version.Error!);
            }

            var planVersion = version.Value.Versions.FirstOrDefault();
            if (planVersion is null)
            {
                return Result.Failure<PlanEnsured>(
                    SeedErrors.InvalidState("The plan version was created without a version response."));
            }

            return Result.Success(new PlanEnsured(planVersion.PlanVersionId, true));
        }

        private Task<Result<TResponse>> SendAsync<TResponse>(
            IRequest<Result<TResponse>> request,
            CancellationToken cancellationToken)
        {
            return scopes.RunAsync(
                (provider, token) => provider.GetRequiredService<ISender>().Send(request, token),
                cancellationToken);
        }

        private sealed record PlanEnsured(Guid PlanVersionId, bool Created);
    }
}
