using CafeHub.Application.Notifications;
using CafeHub.Application.Notifications.Queries;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Notifications;

namespace CafeHub.UnitTests.Notifications.Application
{
    public sealed class ListNotificationAttemptsQueryTests
    {
        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task Handler_DefaultsToFailedAndAbandonedNewestFirst()
        {
            var store = new InMemoryNotificationAttemptStore();
            store.Attempts.Add(Attempt("TenantReady", 0, NotificationAttemptState.Sent, Now));
            store.Attempts.Add(Attempt("TenantReady", 1, NotificationAttemptState.Failed, Now.AddMinutes(1)));
            store.Attempts.Add(Attempt("InventoryAlert", 2, NotificationAttemptState.Abandoned, Now.AddMinutes(2)));

            var handler = new ListNotificationAttemptsQueryHandler(store, new PaginationOptions());
            var result = await handler.Handle(new ListNotificationAttemptsQuery(), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Null(store.LastListState);
            Assert.Equal(2, result.Value.Items.Count);
            Assert.Equal(NotificationAttemptState.Abandoned, result.Value.Items[0].State);
            Assert.Equal(NotificationAttemptState.Failed, result.Value.Items[1].State);
        }

        [Fact]
        public async Task Handler_PassesTheRequestedStateAndPageSize()
        {
            var store = new InMemoryNotificationAttemptStore();
            store.Attempts.Add(Attempt("TenantReady", 0, NotificationAttemptState.Sent, Now));
            store.Attempts.Add(Attempt("TenantReady", 2, NotificationAttemptState.Sent, Now.AddMinutes(2)));
            store.Attempts.Add(Attempt("TenantReady", 1, NotificationAttemptState.Failed, Now.AddMinutes(1)));

            var handler = new ListNotificationAttemptsQueryHandler(store, new PaginationOptions());
            var result = await handler.Handle(
                new ListNotificationAttemptsQuery { State = NotificationAttemptState.Sent, Page = 2, PageSize = 1 },
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(NotificationAttemptState.Sent, store.LastListState);
            Assert.Equal((2, 1), store.LastPageRequest);
            Assert.Equal(2, result.Value.Page);
            var item = Assert.Single(result.Value.Items);
            Assert.Equal(NotificationAttemptState.Sent, item.State);
            Assert.Null(result.Value.TotalCount);
        }

        [Fact]
        public void Validator_RefusesAnUndefinedStateFilter()
        {
            var validator = new ListNotificationAttemptsQueryValidator(new PaginationOptions());

            var result = validator.Validate(
                new ListNotificationAttemptsQuery { State = (NotificationAttemptState)99 });

            Assert.False(result.IsValid);
            Assert.Contains(
                result.Errors,
                failure => failure.PropertyName == "state"
                    && failure.ErrorCode == NotificationErrors.InvalidStateFilterCode);
        }

        [Fact]
        public void Validator_AcceptsDefinedStatesAndTheDefaultPage()
        {
            var validator = new ListNotificationAttemptsQueryValidator(new PaginationOptions());

            Assert.True(validator.Validate(
                new ListNotificationAttemptsQuery { State = NotificationAttemptState.Abandoned }).IsValid);
            Assert.True(validator.Validate(new ListNotificationAttemptsQuery()).IsValid);
        }

        private static NotificationAttempt Attempt(
            string kind,
            int minutes,
            NotificationAttemptState state,
            DateTimeOffset createdAt)
        {
            var attempt = NotificationAttempt.Create(
                Guid.CreateVersion7(),
                kind,
                TenantId,
                $"{kind}:{Guid.CreateVersion7():D}",
                "tenant.ready",
                "owner@example.test",
                new Dictionary<string, string> { ["cafeName"] = "Cafe Name" },
                createdAt);

            if (state == NotificationAttemptState.Sent)
            {
                attempt.MarkSent(createdAt);
            }
            else if (state == NotificationAttemptState.Failed)
            {
                attempt.MarkFailed(createdAt, NotificationErrors.SendFailedCode, createdAt.AddMinutes(minutes + 1));
            }
            else if (state == NotificationAttemptState.Abandoned)
            {
                attempt.MarkAbandoned(createdAt, NotificationErrors.SendFailedCode);
            }

            return attempt;
        }
    }
}
