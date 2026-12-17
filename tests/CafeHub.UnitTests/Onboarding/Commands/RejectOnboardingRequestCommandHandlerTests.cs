using CafeHub.Application;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.Commands;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.Application.Subscriptions.Contracts;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Subscriptions;
using CafeHub.UnitTests.Onboarding.Application;
using CafeHub.UnitTests.Plans;
using FluentValidation.TestHelper;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Onboarding.Commands
{
    public sealed class RejectOnboardingRequestCommandHandlerTests
    {
        private sealed class FakeCurrentUser : ICurrentUser
        {
            public bool IsAuthenticated { get; set; } = true;
            public Guid? AdminId { get; set; } = Guid.CreateVersion7();
            public IReadOnlyCollection<string> Roles { get; set; } = new[] { "SuperAdmin" };
        }

        private sealed class FakeSubscriptionRepository : ISubscriptionRepository
        {
            public Subscription? Subscription { get; set; }
            public Subscription? PersistedSubscription { get; private set; }
            public int FindCallCount { get; private set; }
            public int UpdateCallCount { get; private set; }

            public Task<Subscription?> FindByOnboardingRequestIdAsync(
                Guid onboardingRequestId,
                CancellationToken cancellationToken)
            {
                FindCallCount++;
                return Task.FromResult(Subscription is null ? null : Copy(Subscription));
            }

            public Task AddAsync(
                Subscription subscription,
                SubscriptionPeriod initialPeriod,
                CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task UpdateAsync(Subscription subscription, CancellationToken cancellationToken)
            {
                UpdateCallCount++;
                PersistedSubscription = Copy(subscription);
                return Task.CompletedTask;
            }

            private static Subscription Copy(Subscription subscription)
            {
                var copy = Subscription.Create(
                    subscription.Id,
                    subscription.OnboardingRequestId,
                    subscription.TenantId,
                    subscription.Status,
                    subscription.CreatedAt,
                    subscription.CreatedBy);
                typeof(Subscription)
                    .GetProperty(nameof(Subscription.UpdatedAt))!
                    .SetValue(copy, subscription.UpdatedAt);
                typeof(Subscription)
                    .GetProperty(nameof(Subscription.UpdatedBy))!
                    .SetValue(copy, subscription.UpdatedBy);
                return copy;
            }
        }

        private sealed class FakeSubscriptionLifecycleStore : ISubscriptionLifecycleStore
        {
            public SubscriptionPeriod? LatestPeriod { get; set; }
            public List<SubscriptionHistory> History { get; } = new();

            public Task<Subscription?> FindAsync(
                Guid subscriptionId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult<Subscription?>(null);
            }

            public Task<SubscriptionPeriod?> FindLatestPeriodAsync(
                Guid subscriptionId,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(LatestPeriod);
            }

            public void AddHistory(SubscriptionHistory history)
            {
                History.Add(history);
            }
        }

        private static readonly Guid RequestId = Guid.CreateVersion7();
        private static readonly Guid PlanVersionId = Guid.CreateVersion7();
        private static readonly Guid ReviewerId = Guid.CreateVersion7();

        private static OnboardingRequest PaidRequest()
        {
            var request = OnboardingRequest.CreateForPublicRegistration(
                RequestId,
                PlanVersionId,
                "owner@example.com",
                "Owner Name",
                null,
                "Cafe Name",
                "hash",
                "my-cafe",
                new DateTimeOffset(2026, 10, 21, 10, 0, 0, TimeSpan.Zero));
            request.TransitionTo(OnboardingRequestStatus.PaidAwaitingReview, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero));
            return request;
        }

        private static Subscription ActiveSubscription()
        {
            return Subscription.Create(
                Guid.CreateVersion7(),
                RequestId,
                null,
                SubscriptionStatus.Active,
                new DateTimeOffset(2026, 10, 21, 10, 0, 0, TimeSpan.Zero));
        }

        private static SubscriptionPeriod ActivePeriod(Guid subscriptionId)
        {
            return SubscriptionPeriod.Create(
                Guid.CreateVersion7(),
                subscriptionId,
                PlanVersionId,
                1,
                SubscriptionPeriodStatus.Active,
                49.99m,
                "usd",
                new DateTimeOffset(2026, 10, 21, 10, 0, 0, TimeSpan.Zero),
                null,
                null,
                new DateTimeOffset(2026, 10, 21, 10, 0, 0, TimeSpan.Zero));
        }

        private static RejectOnboardingRequestCommandHandler BuildHandler(
            FakeOnboardingRequestStore store,
            FakeMasterUnitOfWork unitOfWork,
            RecordingPlanAuditWriter auditWriter,
            FakeCurrentUser currentUser,
            TimeProvider? timeProvider = null,
            FakeSubscriptionRepository? subscriptionRepository = null,
            FakeSubscriptionLifecycleStore? subscriptionLifecycleStore = null)
        {
            return new RejectOnboardingRequestCommandHandler(
                store,
                subscriptionRepository ?? new FakeSubscriptionRepository(),
                subscriptionLifecycleStore ?? new FakeSubscriptionLifecycleStore(),
                unitOfWork,
                auditWriter,
                currentUser,
                timeProvider ?? TimeProvider.System);
        }

        [Fact]
        public async Task Send_Success_UsesOnlyHandlerOwnedMasterTransaction()
        {
            var request = PaidRequest();
            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };
            await using var provider = new ServiceCollection()
                .AddApplication()
                .AddSingleton<IOnboardingRequestStore>(store)
                .AddSingleton<ISubscriptionRepository>(new FakeSubscriptionRepository())
                .AddSingleton<ISubscriptionLifecycleStore>(new FakeSubscriptionLifecycleStore())
                .AddSingleton<IMasterUnitOfWork>(unitOfWork)
                .AddSingleton<IPlatformAuditWriter>(auditWriter)
                .AddSingleton<ICurrentUser>(currentUser)
                .AddSingleton(TimeProvider.System)
                .BuildServiceProvider();

            var result = await provider.GetRequiredService<ISender>().Send(
                new RejectOnboardingRequestCommand(RequestId, "Reason"));

            Assert.True(result.IsSuccess);
            Assert.Equal(1, unitOfWork.BeginCount);
            Assert.Equal(1, unitOfWork.CommitCount);
            Assert.Equal(0, unitOfWork.RollbackCount);
            Assert.Single(auditWriter.Entries);
        }

        [Fact]
        public async Task Handle_Success_RecordsReviewerTimeReasonAndAudit_NoSideEffects()
        {
            var request = PaidRequest();
            var now = new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser, new FakeTimeProvider(now));

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "  cafes not viable  "),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            var response = result.Value!;
            Assert.Equal(RequestId, response.RequestId);
            Assert.Equal(OnboardingRequestStatus.Rejected.ToString(), response.State);

            // Request rejected with reviewer, time, and trimmed reason
            Assert.Equal(OnboardingRequestStatus.Rejected, request.Status);
            Assert.Equal(ReviewerId, request.ReviewedBy);
            Assert.Equal(now, request.ReviewedAt);
            Assert.Equal("cafes not viable", request.RejectionReason);

            // Audit entry written without the reason text
            Assert.Single(auditWriter.Entries);
            Assert.Equal("onboarding.rejected.succeeded", auditWriter.Entries[0].Action);
            Assert.Equal(PlatformAuditActorKind.Admin, auditWriter.Entries[0].ActorKind);
            Assert.Equal(PlatformAuditOutcome.Succeeded, auditWriter.Entries[0].Outcome);
            Assert.Null(auditWriter.Entries[0].Reason);
            Assert.DoesNotContain("cafes", auditWriter.Entries[0].Action, StringComparison.OrdinalIgnoreCase);

            // Transaction used
            Assert.Equal(1, unitOfWork.BeginCount);
            Assert.Equal(1, unitOfWork.CommitCount);
            Assert.Equal(0, unitOfWork.RollbackCount);
        }

        [Fact]
        public async Task Handle_EmptyReason_IsAllowed()
        {
            var request = PaidRequest();

            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, ""),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(string.Empty, request.RejectionReason);
        }

        [Fact]
        public async Task Handle_RepeatedRejection_IsIdempotent()
        {
            var request = PaidRequest();
            request.Reject(ReviewerId, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero), "First reason");

            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Second reason"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            // No new update or audit write for idempotent repeat
            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, unitOfWork.BeginCount);
            Assert.Empty(auditWriter.Entries);
        }

        [Fact]
        public async Task Handle_PaidRequestWithSubscription_CancelsSubscriptionAndWritesHistoryAndAudit()
        {
            var request = PaidRequest();
            var now = new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
            var subscription = ActiveSubscription();
            var period = ActivePeriod(subscription.Id);
            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var subscriptionRepository = new FakeSubscriptionRepository { Subscription = subscription };
            var lifecycleStore = new FakeSubscriptionLifecycleStore { LatestPeriod = period };

            var handler = BuildHandler(
                store,
                unitOfWork,
                auditWriter,
                new FakeCurrentUser { AdminId = ReviewerId },
                new FakeTimeProvider(now),
                subscriptionRepository,
                lifecycleStore);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "  cafes not viable  "),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(OnboardingRequestStatus.Rejected, request.Status);

            Assert.Equal(1, subscriptionRepository.FindCallCount);
            Assert.Equal(1, subscriptionRepository.UpdateCallCount);
            var persisted = subscriptionRepository.PersistedSubscription;
            Assert.NotNull(persisted);
            Assert.Equal(SubscriptionStatus.Cancelled, persisted!.Status);
            Assert.Equal(ReviewerId, persisted.UpdatedBy);
            Assert.Equal(now, persisted.UpdatedAt);
            Assert.Equal(RequestId, persisted.OnboardingRequestId);
            Assert.Null(persisted.TenantId);
            Assert.Equal(SubscriptionStatus.Active, subscription.Status);

            var history = Assert.Single(lifecycleStore.History);
            Assert.Equal(subscription.Id, history.SubscriptionId);
            Assert.Equal(SubscriptionStatus.Active, history.FromStatus);
            Assert.Equal(SubscriptionStatus.Cancelled, history.ToStatus);
            Assert.Equal(PlanVersionId, history.PlanVersionId);
            Assert.Equal(1, history.PeriodNumber);
            Assert.Equal(ReviewerId, history.ActorPlatformAdminId);
            Assert.Null(history.ActorReference);
            Assert.Null(history.Reason);
            Assert.Equal(now, history.OccurredAt);

            Assert.Equal(SubscriptionPeriodStatus.Active, period.PeriodStatus);
            Assert.Null(period.EndsAt);

            Assert.Equal(2, auditWriter.Entries.Count);
            var onboardingAudit = Assert.Single(
                auditWriter.Entries,
                entry => entry.Action == "onboarding.rejected.succeeded");
            Assert.Equal(PlatformAuditActorKind.Admin, onboardingAudit.ActorKind);
            Assert.Equal("onboarding_request", onboardingAudit.TargetType);
            Assert.Equal(RequestId, onboardingAudit.TargetId);
            var subscriptionAudit = Assert.Single(
                auditWriter.Entries,
                entry => entry.Action == "subscription.lifecycle.succeeded");
            Assert.Equal(PlatformAuditActorKind.Admin, subscriptionAudit.ActorKind);
            Assert.Equal("subscription", subscriptionAudit.TargetType);
            Assert.Equal(subscription.Id, subscriptionAudit.TargetId);
            Assert.Equal(PlatformAuditOutcome.Succeeded, subscriptionAudit.Outcome);

            Assert.Equal(1, unitOfWork.BeginCount);
            Assert.Equal(1, unitOfWork.CommitCount);
            Assert.Equal(0, unitOfWork.RollbackCount);
        }

        [Fact]
        public async Task Handle_PaidRequestWithoutSubscription_StillSucceeds()
        {
            var request = PaidRequest();
            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var subscriptionRepository = new FakeSubscriptionRepository();
            var lifecycleStore = new FakeSubscriptionLifecycleStore();

            var handler = BuildHandler(
                store,
                unitOfWork,
                auditWriter,
                new FakeCurrentUser { AdminId = ReviewerId },
                new FakeTimeProvider(new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero)),
                subscriptionRepository,
                lifecycleStore);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Reason"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(OnboardingRequestStatus.Rejected, request.Status);
            Assert.Equal(1, subscriptionRepository.FindCallCount);
            Assert.Equal(0, subscriptionRepository.UpdateCallCount);
            Assert.Null(subscriptionRepository.PersistedSubscription);
            Assert.Empty(lifecycleStore.History);
            var audit = Assert.Single(auditWriter.Entries);
            Assert.Equal("onboarding.rejected.succeeded", audit.Action);
            Assert.Equal(1, unitOfWork.BeginCount);
            Assert.Equal(1, unitOfWork.CommitCount);
            Assert.Equal(0, unitOfWork.RollbackCount);
        }

        [Fact]
        public async Task Handle_RepeatedRejectionWithSubscription_WritesNoHistoryOrAudit()
        {
            var request = PaidRequest();
            request.Reject(ReviewerId, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero), "First reason");
            var subscription = ActiveSubscription();
            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var subscriptionRepository = new FakeSubscriptionRepository { Subscription = subscription };
            var lifecycleStore = new FakeSubscriptionLifecycleStore { LatestPeriod = ActivePeriod(subscription.Id) };

            var handler = BuildHandler(
                store,
                unitOfWork,
                auditWriter,
                new FakeCurrentUser { AdminId = ReviewerId },
                null,
                subscriptionRepository,
                lifecycleStore);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Second reason"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, subscriptionRepository.FindCallCount);
            Assert.Equal(0, subscriptionRepository.UpdateCallCount);
            Assert.Empty(lifecycleStore.History);
            Assert.Empty(auditWriter.Entries);
            Assert.Equal(0, unitOfWork.BeginCount);
        }

        [Fact]
        public async Task Handle_ApprovedRequestWithSubscription_IsUnchanged()
        {
            var request = PaidRequest();
            request.Approve(ReviewerId, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero));
            var subscription = ActiveSubscription();
            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var subscriptionRepository = new FakeSubscriptionRepository { Subscription = subscription };
            var lifecycleStore = new FakeSubscriptionLifecycleStore { LatestPeriod = ActivePeriod(subscription.Id) };

            var handler = BuildHandler(
                store,
                unitOfWork,
                auditWriter,
                new FakeCurrentUser { AdminId = ReviewerId },
                null,
                subscriptionRepository,
                lifecycleStore);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Reason"),
                CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Equal(OnboardingErrors.RequestNotRejectableCode, result.Error!.Code);
            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, subscriptionRepository.FindCallCount);
            Assert.Equal(0, subscriptionRepository.UpdateCallCount);
            Assert.Empty(lifecycleStore.History);
            Assert.Empty(auditWriter.Entries);
            Assert.Equal(0, unitOfWork.BeginCount);
        }

        [Fact]
        public async Task Handle_ApprovedRequest_ReturnsRequestNotRejectable()
        {
            var request = PaidRequest();
            request.Approve(ReviewerId, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero));

            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Reason"),
                CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Equal(OnboardingErrors.RequestNotRejectableCode, result.Error!.Code);
            Assert.Equal(ErrorType.Conflict, result.Error.Type);

            // Nothing changed
            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, unitOfWork.BeginCount);
        }

        [Theory]
        [InlineData(OnboardingRequestStatus.AwaitingPayment)]
        [InlineData(OnboardingRequestStatus.PaymentFailed)]
        [InlineData(OnboardingRequestStatus.Cancelled)]
        public async Task Handle_NotReadyForReview_ReturnsRequestNotRejectable(OnboardingRequestStatus status)
        {
            var request = PaidRequest();
            request.TransitionTo(status, new DateTimeOffset(2026, 10, 21, 11, 0, 0, TimeSpan.Zero));

            var store = new FakeOnboardingRequestStore(request);
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(RequestId, "Reason"),
                CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Equal(OnboardingErrors.RequestNotRejectableCode, result.Error!.Code);
            Assert.Equal(ErrorType.Conflict, result.Error.Type);

            // Nothing changed
            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, unitOfWork.BeginCount);
        }

        [Fact]
        public async Task Handle_UnknownRequest_ReturnsRequestNotFound()
        {
            var store = new FakeOnboardingRequestStore();
            var unitOfWork = new FakeMasterUnitOfWork();
            var auditWriter = new RecordingPlanAuditWriter();
            var currentUser = new FakeCurrentUser { AdminId = ReviewerId };

            var handler = BuildHandler(store, unitOfWork, auditWriter, currentUser);

            var result = await handler.Handle(
                new RejectOnboardingRequestCommand(Guid.CreateVersion7(), "Reason"),
                CancellationToken.None);

            Assert.False(result.IsSuccess);
            Assert.Equal(OnboardingErrors.RequestNotFoundCode, result.Error!.Code);
            Assert.Equal(ErrorType.NotFound, result.Error.Type);

            Assert.Equal(0, store.UpdateCallCount);
            Assert.Equal(0, unitOfWork.BeginCount);
        }

        [Fact]
        public void Validator_RejectsEmptyRequestId()
        {
            var validator = new RejectOnboardingRequestCommandValidator();
            var command = new RejectOnboardingRequestCommand(Guid.Empty, "Reason");

            var result = validator.TestValidate(command);

            result.ShouldHaveValidationErrorFor("RequestId");
        }

        [Fact]
        public void Validator_RejectsReasonOver500Chars()
        {
            var validator = new RejectOnboardingRequestCommandValidator();
            var longReason = new string('a', 501);
            var command = new RejectOnboardingRequestCommand(RequestId, longReason);

            var result = validator.TestValidate(command);

            result.ShouldHaveValidationErrorFor("Reason");
        }

        [Fact]
        public void Validator_AllowsReasonUpTo500Chars()
        {
            var validator = new RejectOnboardingRequestCommandValidator();
            var maxReason = new string('a', 500);
            var command = new RejectOnboardingRequestCommand(RequestId, maxReason);

            var result = validator.TestValidate(command);

            result.ShouldNotHaveValidationErrorFor("Reason");
        }

        [Fact]
        public void Validator_AllowsEmptyReason()
        {
            var validator = new RejectOnboardingRequestCommandValidator();
            var command = new RejectOnboardingRequestCommand(RequestId, "");

            var result = validator.TestValidate(command);

            result.ShouldNotHaveValidationErrorFor("Reason");
        }

        private sealed class FakeTimeProvider : TimeProvider
        {
            private readonly DateTimeOffset _now;
            public FakeTimeProvider(DateTimeOffset now) => _now = now;
            public override DateTimeOffset GetUtcNow() => _now;
        }
    }
}
