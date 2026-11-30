using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.Commands;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Onboarding.PaymentGateway;
using CafeHub.Domain.Onboarding;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedOnboardingRequestsStep(
        ISeedScopeFactory scopes,
        SeedOptions options,
        SeedRunState state) : ISeedStep
    {
        public string Name => "platform-onboarding-requests";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
        {
            if (state.NagmaPlanVersionId == Guid.Empty || state.QamarPlanVersionId == Guid.Empty)
            {
                return Result.Failure<SeedStepOutcome>(
                    SeedErrors.InvalidState("The demo plan versions were not resolved by the plans step."));
            }

            var password = options.DemoPassword!;
            var outcomes = new List<Outcome>();

            var nagma = await EnsureDemoCafeAsync(
                SeedDemoData.NagmaOwnerEmail,
                SeedDemoData.NagmaOwnerName,
                SeedDemoData.NagmaName,
                SeedDemoData.NagmaSlug,
                state.NagmaPlanVersionId,
                password,
                cancellationToken);
            if (nagma.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(nagma.Error!);
            }

            outcomes.Add(nagma.Value);

            var qamar = await EnsureDemoCafeAsync(
                SeedDemoData.QamarOwnerEmail,
                SeedDemoData.QamarOwnerName,
                SeedDemoData.QamarName,
                SeedDemoData.QamarSlug,
                state.QamarPlanVersionId,
                password,
                cancellationToken);
            if (qamar.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(qamar.Error!);
            }

            outcomes.Add(qamar.Value);

            var pending = await EnsurePendingExampleAsync(password, cancellationToken);
            if (pending.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(pending.Error!);
            }

            outcomes.Add(pending.Value);

            var rejected = await EnsureRejectedExampleAsync(password, cancellationToken);
            if (rejected.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(rejected.Error!);
            }

            outcomes.Add(rejected.Value);

            if (outcomes.Any(outcome => outcome.Created))
            {
                return Result.Success(SeedStepOutcome.Created());
            }

            var skipped = outcomes.FirstOrDefault(outcome => outcome.SkippedReason is not null);
            return Result.Success(skipped is not null
                ? SeedStepOutcome.Skipped(skipped.SkippedReason!)
                : SeedStepOutcome.Exists());
        }

        private async Task<Result<Outcome>> EnsureDemoCafeAsync(
            string email,
            string fullName,
            string cafeName,
            string slug,
            Guid planVersionId,
            string password,
            CancellationToken cancellationToken)
        {
            var loaded = await LoadOrRegisterAsync(
                email,
                fullName,
                cafeName,
                slug,
                planVersionId,
                password,
                cancellationToken);
            if (loaded.IsFailure)
            {
                return Result.Failure<Outcome>(loaded.Error!);
            }

            var request = loaded.Value;
            var status = request.Status;

            if (status == OnboardingRequestStatus.AwaitingPayment)
            {
                var paid = await PayAsync(request.Id, cancellationToken);
                if (paid.IsFailure)
                {
                    return Result.Failure<Outcome>(paid.Error!);
                }

                status = paid.Value.State;
            }

            if (status == OnboardingRequestStatus.Approved)
            {
                return Result.Success(new Outcome(request.Created, null));
            }

            if (status != OnboardingRequestStatus.PaidAwaitingReview)
            {
                return Result.Failure<Outcome>(SeedErrors.RequestStateConflict(email, status));
            }

            var approved = await SendAsync(
                new ApproveOnboardingRequestCommand(request.Id)
                {
                    IdempotencyKey = $"seed-approval-{request.Id:N}",
                },
                cancellationToken);
            if (approved.IsFailure)
            {
                return Result.Failure<Outcome>(approved.Error!);
            }

            return Result.Success(new Outcome(true, null));
        }

        private async Task<Result<Outcome>> EnsurePendingExampleAsync(
            string password,
            CancellationToken cancellationToken)
        {
            var loaded = await LoadOrRegisterAsync(
                SeedDemoData.PendingEmail,
                SeedDemoData.PendingName,
                SeedDemoData.PendingCafeName,
                SeedDemoData.PendingSlug,
                state.NagmaPlanVersionId,
                password,
                cancellationToken);
            if (loaded.IsFailure)
            {
                return Result.Failure<Outcome>(loaded.Error!);
            }

            var request = loaded.Value;
            return request.Status == OnboardingRequestStatus.AwaitingPayment
                ? Result.Success(new Outcome(request.Created, null))
                : Result.Success(new Outcome(
                    false,
                    $"The pending example is in state {request.Status} and is not changed."));
        }

        private async Task<Result<Outcome>> EnsureRejectedExampleAsync(
            string password,
            CancellationToken cancellationToken)
        {
            var loaded = await LoadOrRegisterAsync(
                SeedDemoData.RejectedEmail,
                SeedDemoData.RejectedName,
                SeedDemoData.RejectedCafeName,
                SeedDemoData.RejectedSlug,
                state.QamarPlanVersionId,
                password,
                cancellationToken);
            if (loaded.IsFailure)
            {
                return Result.Failure<Outcome>(loaded.Error!);
            }

            var request = loaded.Value;
            var status = request.Status;

            if (status == OnboardingRequestStatus.AwaitingPayment)
            {
                var paid = await PayAsync(request.Id, cancellationToken);
                if (paid.IsFailure)
                {
                    return Result.Failure<Outcome>(paid.Error!);
                }

                status = paid.Value.State;
            }

            if (status == OnboardingRequestStatus.Rejected)
            {
                return Result.Success(new Outcome(request.Created, null));
            }

            if (status == OnboardingRequestStatus.Approved)
            {
                return Result.Success(new Outcome(
                    false,
                    "The rejected example was approved by an earlier run and is not deleted."));
            }

            if (status != OnboardingRequestStatus.PaidAwaitingReview)
            {
                return Result.Failure<Outcome>(SeedErrors.RequestStateConflict(SeedDemoData.RejectedEmail, status));
            }

            var rejected = await SendAsync(
                new RejectOnboardingRequestCommand(request.Id, SeedDemoData.RejectedReason)
                {
                    IdempotencyKey = $"seed-rejection-{request.Id:N}",
                },
                cancellationToken);
            if (rejected.IsFailure)
            {
                return Result.Failure<Outcome>(rejected.Error!);
            }

            return Result.Success(new Outcome(true, null));
        }

        private async Task<Result<RequestState>> LoadOrRegisterAsync(
            string email,
            string fullName,
            string cafeName,
            string slug,
            Guid planVersionId,
            string password,
            CancellationToken cancellationToken)
        {
            var emailLower = email.ToLowerInvariant();
            var existing = await scopes.RunAsync(
                (provider, token) => provider
                    .GetRequiredService<IOnboardingRequestStore>()
                    .FindPublicByEmailAsync(emailLower, token),
                cancellationToken);
            if (existing is not null)
            {
                return Result.Success(new RequestState(existing.Id, existing.Status, false));
            }

            var registered = await SendAsync(
                new RegisterOwnerCommand(email, fullName, null, cafeName, password, slug, planVersionId),
                cancellationToken);
            if (registered.IsFailure)
            {
                return Result.Failure<RequestState>(registered.Error!);
            }

            return Result.Success(new RequestState(
                registered.Value.RequestId,
                registered.Value.State,
                true));
        }

        private Task<Result<PaymentOutcomeResponse>> PayAsync(
            Guid requestId,
            CancellationToken cancellationToken)
        {
            return SendAsync(
                new PayOnboardingRequestCommand(requestId)
                {
                    IdempotencyKey = $"seed-payment-{requestId:N}",
                },
                cancellationToken);
        }

        private Task<Result<TResponse>> SendAsync<TResponse>(
            IRequest<Result<TResponse>> request,
            CancellationToken cancellationToken)
        {
            return scopes.RunAsync(
                (provider, token) => provider.GetRequiredService<ISender>().Send(request, token),
                cancellationToken);
        }

        private sealed record RequestState(Guid Id, OnboardingRequestStatus Status, bool Created);

        private sealed record Outcome(bool Created, string? SkippedReason);
    }
}
