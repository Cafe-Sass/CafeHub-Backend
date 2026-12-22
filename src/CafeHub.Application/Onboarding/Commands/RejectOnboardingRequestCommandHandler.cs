using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.Application.Subscriptions;
using CafeHub.Application.Subscriptions.Contracts;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Subscriptions;

namespace CafeHub.Application.Onboarding.Commands
{
    public sealed class RejectOnboardingRequestCommandHandler
        : ICommandHandler<RejectOnboardingRequestCommand, RejectionResponse>
    {
        private const string SucceededAction = "onboarding.rejected.succeeded";
        private const string TargetType = "onboarding_request";
        private const string SubscriptionSucceededAction = "subscription.lifecycle.succeeded";
        private const string SubscriptionTargetType = "subscription";

        private readonly IOnboardingRequestStore onboardingRequestStore;
        private readonly ISubscriptionRepository subscriptionRepository;
        private readonly ISubscriptionLifecycleStore subscriptionLifecycleStore;
        private readonly IMasterUnitOfWork unitOfWork;
        private readonly IPlatformAuditWriter auditWriter;
        private readonly ICurrentUser currentUser;
        private readonly TimeProvider timeProvider;

        public RejectOnboardingRequestCommandHandler(
            IOnboardingRequestStore onboardingRequestStore,
            ISubscriptionRepository subscriptionRepository,
            ISubscriptionLifecycleStore subscriptionLifecycleStore,
            IMasterUnitOfWork unitOfWork,
            IPlatformAuditWriter auditWriter,
            ICurrentUser currentUser,
            TimeProvider timeProvider)
        {
            this.onboardingRequestStore = onboardingRequestStore ?? throw new ArgumentNullException(nameof(onboardingRequestStore));
            this.subscriptionRepository = subscriptionRepository ?? throw new ArgumentNullException(nameof(subscriptionRepository));
            this.subscriptionLifecycleStore = subscriptionLifecycleStore ?? throw new ArgumentNullException(nameof(subscriptionLifecycleStore));
            this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            this.auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            this.currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
            this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        }

        public async Task<Result<RejectionResponse>> Handle(
            RejectOnboardingRequestCommand command,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            var now = timeProvider.GetUtcNow();

            var request = await onboardingRequestStore.FindByIdAsync(command.RequestId, cancellationToken);
            if (request is null)
            {
                return Result.Failure<RejectionResponse>(OnboardingErrors.RequestNotFound());
            }

            // Already rejected: idempotent, return the same response.
            if (request.Status == OnboardingRequestStatus.Rejected)
            {
                return Result.Success(new RejectionResponse(command.RequestId, request.Status.ToString()));
            }

            // Not ready for review (or already approved): cannot reject.
            if (request.Status != OnboardingRequestStatus.PaidAwaitingReview)
            {
                return Result.Failure<RejectionResponse>(OnboardingErrors.RequestNotRejectable());
            }

            var reviewerId = currentUser.AdminId ?? throw new InvalidOperationException("The reviewing administrator is required.");

            var reason = command.Reason?.Trim();

            await unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                var subscription = await subscriptionRepository.FindByOnboardingRequestIdAsync(
                    command.RequestId,
                    cancellationToken);

                if (subscription is not null)
                {
                    var previousStatus = subscription.Status;
                    if (!subscription.TransitionTo(SubscriptionStatus.Cancelled, now, reviewerId))
                    {
                        await unitOfWork.RollbackTransactionAsync(cancellationToken);
                        return Result.Failure<RejectionResponse>(SubscriptionErrors.InvalidTransition());
                    }

                    await subscriptionRepository.UpdateAsync(subscription, cancellationToken);

                    var latestPeriod = await subscriptionLifecycleStore.FindLatestPeriodAsync(
                        subscription.Id,
                        cancellationToken);

                    subscriptionLifecycleStore.AddHistory(SubscriptionHistory.Create(
                        Guid.CreateVersion7(),
                        subscription.Id,
                        previousStatus,
                        subscription.Status,
                        latestPeriod?.PlanVersionId,
                        latestPeriod?.PeriodNumber,
                        reviewerId,
                        null,
                        null,
                        now));

                    auditWriter.Write(new PlatformAuditEntry
                    {
                        ActorKind = PlatformAuditActorKind.Admin,
                        Action = SubscriptionSucceededAction,
                        TargetType = SubscriptionTargetType,
                        TargetId = subscription.Id,
                        Outcome = PlatformAuditOutcome.Succeeded,
                    });
                }

                request.Reject(reviewerId, now, reason);

                await onboardingRequestStore.UpdateAsync(request, cancellationToken);

                auditWriter.Write(new PlatformAuditEntry
                {
                    ActorKind = PlatformAuditActorKind.Admin,
                    Action = SucceededAction,
                    TargetType = TargetType,
                    TargetId = command.RequestId,
                    Outcome = PlatformAuditOutcome.Succeeded,
                });

                await unitOfWork.CommitTransactionAsync(cancellationToken);

                return Result.Success(new RejectionResponse(command.RequestId, request.Status.ToString()));
            }
            catch (Exception)
            {
                await unitOfWork.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }
    }
}
