using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Commands;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Infrastructure.Metrics;
using CafeHub.UnitTests.Metrics;

namespace CafeHub.UnitTests.Orders
{
    public sealed class ExpireStaleOrdersCommandHandlerTests
    {
        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid OrderId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid StationId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-22T10:00:00Z");

        [Fact]
        public async Task TheBranchScopeIsForwardedToTheStore()
        {
            var store = new FakeOrderExpiryStore([Expired(OrderId)]);
            var handler = CreateHandler(store);

            var result = await handler.Handle(new ExpireStaleOrdersCommand(BranchId, null), default);

            Assert.True(result.IsSuccess);
            Assert.Equal([OrderId], result.Value);
            Assert.Equal(BranchId, store.LastBranchId);
            Assert.Null(store.LastOrderId);
            Assert.Equal(Now, store.LastNow);
        }

        [Fact]
        public async Task TheSingleOrderScopeIsForwardedToTheStore()
        {
            var store = new FakeOrderExpiryStore([]);
            var handler = CreateHandler(store);

            await handler.Handle(new ExpireStaleOrdersCommand(null, OrderId), default);

            Assert.Null(store.LastBranchId);
            Assert.Equal(OrderId, store.LastOrderId);
        }

        [Fact]
        public async Task AnEmptyExpiryIsASuccessfulNoOp()
        {
            var store = new FakeOrderExpiryStore([]);
            var handler = CreateHandler(store);

            var result = await handler.Handle(new ExpireStaleOrdersCommand(BranchId, null), default);

            Assert.True(result.IsSuccess);
            Assert.Empty(result.Value);
        }

        [Fact]
        public async Task ExpiringOrdersEmitsTheNumberOfOrdersClosed()
        {
            using var collector = new MetricCollector("cafehub.orders.expired");
            var store = new FakeOrderExpiryStore([Expired(OrderId), Expired(Guid.CreateVersion7())]);

            await CreateHandler(store).Handle(new ExpireStaleOrdersCommand(BranchId, null), default);

            var measurement = collector.Single("cafehub.orders.expired");
            Assert.Equal(2, measurement.Value);
            Assert.Empty(measurement.Tags);
        }

        [Fact]
        public async Task ExpiredOrdersEnqueueOneChangeEachWithStationRouting()
        {
            var queue = new OrderChangeQueue();
            var store = new FakeOrderExpiryStore([new ExpiredOrder(OrderId, BranchId, [StationId], false)]);
            var handler = CreateHandler(store, queue);

            await handler.Handle(new ExpireStaleOrdersCommand(BranchId, null), default);

            var change = Assert.Single(queue.Drain());
            Assert.Equal(OrderId, change.OrderId);
            Assert.Equal(BranchId, change.BranchId);
            Assert.Equal(OrderChangeKind.Expired, change.Kind);
            Assert.Equal("Expired", change.Status);
            Assert.Equal([StationId], change.StationIds);
            Assert.False(change.HasUnroutedItems);
        }

        private static ExpiredOrder Expired(Guid orderId) => new(orderId, BranchId, [], true);

        private static ExpireStaleOrdersCommandHandler CreateHandler(
            FakeOrderExpiryStore store,
            IOrderChangeQueue? changes = null) =>
            new(store, new FixedClock(Now), new ApplicationMetrics(), changes);

        private sealed class FixedClock(DateTimeOffset now) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }

        private sealed class FakeOrderExpiryStore(IReadOnlyList<ExpiredOrder> expired) : IOrderExpiryStore
        {
            public Guid? LastBranchId { get; private set; }

            public Guid? LastOrderId { get; private set; }

            public DateTimeOffset LastNow { get; private set; }

            public Task<IReadOnlyList<ExpiredOrder>> ExpireStaleOrdersAsync(
                Guid? branchId,
                Guid? orderId,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                LastBranchId = branchId;
                LastOrderId = orderId;
                LastNow = now;
                return Task.FromResult(expired);
            }
        }
    }
}
