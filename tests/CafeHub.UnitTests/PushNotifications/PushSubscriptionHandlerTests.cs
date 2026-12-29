using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Commands;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.PushNotifications.Queries;
using CafeHub.Application.Tenancy;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class PushSubscriptionHandlerTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid UserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-29T10:00:00Z");
        private static readonly WebPushOptions Enabled = new(true, "mailto:alerts@cafehub.test", "public-key", "private-key");

        private readonly FakeStore store = new();
        private readonly FakeCurrentUser currentUser = new();
        private readonly StubTenantContextAccessor contextAccessor = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task SubscribeUpsertsForTheCurrentUserAndReturnsTheId()
        {
            var handler = new SubscribePushCommandHandler(
                Enabled, store, currentUser, contextAccessor, new FixedClock());
            var expiration = Now.AddDays(2).ToUnixTimeMilliseconds();

            var result = await handler.Handle(
                new SubscribePushCommand
                {
                    Endpoint = "https://fcm.googleapis.com/fcm/send/abc",
                    ExpirationTime = expiration,
                    P256dh = "p256dh",
                    Auth = "auth",
                },
                default);

            Assert.True(result.IsSuccess);
            Assert.Equal(store.Id, result.Value.Id);
            Assert.Equal(UserId, store.LastUpsert!.Value.UserId);
            Assert.Equal(Now.AddDays(2), store.LastUpsert.Value.ExpiresAt);
            Assert.Equal(Now, store.LastUpsert.Value.Now);
        }

        [Fact]
        public async Task SubscribeReturns503WhenWebPushIsDisabled()
        {
            var handler = new SubscribePushCommandHandler(
                new WebPushOptions(false, null, null, null), store, currentUser, contextAccessor, new FixedClock());

            var result = await handler.Handle(
                new SubscribePushCommand { Endpoint = "https://fcm.googleapis.com/fcm/send/abc", P256dh = "a", Auth = "b" },
                default);

            Assert.True(result.IsFailure);
            Assert.Equal(PushNotificationsErrors.DisabledCode, result.Error!.Code);
            Assert.Equal(ErrorType.ServiceUnavailable, result.Error.Type);
            Assert.Null(store.LastUpsert);
        }

        [Fact]
        public async Task SubscribeRejectsAnUnauthenticatedOrForeignTenantUser()
        {
            currentUser.TenantId = Guid.NewGuid();
            var handler = new SubscribePushCommandHandler(
                Enabled, store, currentUser, contextAccessor, new FixedClock());

            var result = await handler.Handle(new SubscribePushCommand { Endpoint = "x", P256dh = "a", Auth = "b" }, default);

            Assert.True(result.IsFailure);
            Assert.Equal(AuthErrors.CurrentTenantUserUnavailableCode, result.Error!.Code);
            Assert.Null(store.LastUpsert);
        }

        [Fact]
        public async Task UnsubscribeReturnsSuccessWhenTheOwnSubscriptionIsDeleted()
        {
            store.DeleteResult = true;
            var handler = new UnsubscribePushCommandHandler(store, currentUser, contextAccessor);

            var result = await handler.Handle(new UnsubscribePushCommand(store.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Equal((store.Id, UserId), store.LastDelete);
        }

        [Fact]
        public async Task UnsubscribeReturnsUniformNotFoundWhenTheSubscriptionIsNotOwnedOrMissing()
        {
            store.DeleteResult = false;
            var handler = new UnsubscribePushCommandHandler(store, currentUser, contextAccessor);

            var result = await handler.Handle(new UnsubscribePushCommand(Guid.NewGuid()), default);

            Assert.True(result.IsFailure);
            Assert.Equal(PushNotificationsErrors.SubscriptionNotFoundCode, result.Error!.Code);
            Assert.Equal(ErrorType.NotFound, result.Error.Type);
        }

        [Fact]
        public async Task GetVapidKeyReturnsOnlyThePublicKeyWhenConfigured()
        {
            var handler = new GetVapidKeyQueryHandler(Enabled);

            var result = await handler.Handle(new GetVapidKeyQuery(), default);

            Assert.True(result.IsSuccess);
            Assert.Equal("public-key", result.Value.PublicKey);
        }

        [Fact]
        public async Task GetVapidKeyReturns503WhenDisabled()
        {
            var handler = new GetVapidKeyQueryHandler(new WebPushOptions(false, null, null, null));

            var result = await handler.Handle(new GetVapidKeyQuery(), default);

            Assert.True(result.IsFailure);
            Assert.Equal(PushNotificationsErrors.DisabledCode, result.Error!.Code);
            Assert.Equal(ErrorType.ServiceUnavailable, result.Error.Type);
        }

        private sealed class FixedClock : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeCurrentUser : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => PushSubscriptionHandlerTests.UserId;

            public Guid? TenantId { get; set; } = PushSubscriptionHandlerTests.TenantId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => null;
        }

        private sealed class StubTenantContextAccessor(TenantContext context) : ITenantContextAccessor
        {
            public TenantContext GetRequired() => context;
        }

        private sealed class FakeStore : IPushSubscriptionStore
        {
            public Guid Id { get; } = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

            public bool DeleteResult { get; set; }

            public (Guid UserId, string Endpoint, string P256dh, string Auth, DateTimeOffset? ExpiresAt, DateTimeOffset Now)? LastUpsert { get; private set; }

            public (Guid Id, Guid UserId)? LastDelete { get; private set; }

            public Task<Guid> UpsertAsync(
                Guid userId,
                string endpoint,
                string p256dh,
                string auth,
                DateTimeOffset? expiresAt,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                LastUpsert = (userId, endpoint, p256dh, auth, expiresAt, now);
                return Task.FromResult(Id);
            }

            public Task<bool> DeleteOwnAsync(Guid id, Guid userId, CancellationToken cancellationToken)
            {
                LastDelete = (id, userId);
                return Task.FromResult(DeleteResult);
            }

            public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
                Task.FromResult(true);

            public Task<IReadOnlyList<PushDeliverySubscription>> ListDeliverableAsync(
                Guid branchId,
                IReadOnlyList<Guid> stationIds,
                bool hasUnroutedItems,
                DateTimeOffset now,
                CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<PushDeliverySubscription>>([]);
        }
    }
}
