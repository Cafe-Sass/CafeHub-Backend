using CafeHub.Application.Abstractions.Behaviors;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi.Hubs;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Orders
{
    public sealed class OrderChangePublishingTests
    {
        private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid BranchA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid BranchB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid StationA = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid StationB = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-22T10:00:00Z");

        [Fact]
        public void ForOrder_CarriesTheOrderIdsStatusAndStationRouting()
        {
            var order = OrderWithStations(StationA, StationA, null);

            var change = OrderChange.ForOrder(order, OrderChangeKind.Submitted);

            Assert.Equal(order.Id, change.OrderId);
            Assert.Equal(BranchA, change.BranchId);
            Assert.Equal(OrderChangeKind.Submitted, change.Kind);
            Assert.Equal(OrderStatus.Pending.ToString(), change.Status);
            Assert.Equal([StationA], change.StationIds);
            Assert.True(change.HasUnroutedItems);
        }

        [Fact]
        public void ForOrder_AStationRoutedOrderHasNoUnroutedItems()
        {
            var order = OrderWithStations(StationA, StationB);

            var change = OrderChange.ForOrder(order, OrderChangeKind.Accepted);

            Assert.Equal(OrderChangeKind.Accepted, change.Kind);
            Assert.Equal(OrderStatus.Pending.ToString(), change.Status);
            Assert.False(change.HasUnroutedItems);
            Assert.Equal([StationA, StationB], change.StationIds.OrderBy(id => id));
        }

        [Fact]
        public async Task ACommittedCommandPublishesQueuedChangesAfterTheCommit()
        {
            var steps = new List<string>();
            var queue = new OrderChangeQueue();
            var change = Change(BranchA, [StationA], hasUnrouted: false);
            var publisher = new RecordingPublisher(steps);
            using var services = CreateBehaviorServices(queue, publisher, new RecordingUnitOfWork(steps));
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(change);
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Equal(["begin", "commit", "publish"], steps);
            Assert.Same(change, Assert.Single(publisher.Published));
        }

        [Fact]
        public async Task AFailedCommandNeverPublishesAndClearsQueuedChanges()
        {
            var steps = new List<string>();
            var queue = new OrderChangeQueue();
            var publisher = new RecordingPublisher(steps);
            using var services = CreateBehaviorServices(queue, publisher, new RecordingUnitOfWork(steps));
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Change(BranchA, [StationA], hasUnrouted: false));
                return Task.FromResult(Result.Failure(Error.Conflict("Test.Conflict", "Conflict.")));
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsFailure);
            Assert.Equal(["begin", "rollback"], steps);
            Assert.Empty(publisher.Published);
            Assert.Empty(queue.Drain());
        }

        [Fact]
        public async Task AThrowingCommandNeverPublishesAndClearsQueuedChanges()
        {
            var steps = new List<string>();
            var queue = new OrderChangeQueue();
            var publisher = new RecordingPublisher(steps);
            using var services = CreateBehaviorServices(queue, publisher, new RecordingUnitOfWork(steps));
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Change(BranchA, [StationA], hasUnrouted: false));
                throw new InvalidOperationException("Handler failed.");
            };

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => behavior.Handle(new TestTenantCommand(), next, default));

            Assert.Equal(["begin", "rollback"], steps);
            Assert.Empty(publisher.Published);
            Assert.Empty(queue.Drain());
        }

        [Fact]
        public async Task ANestedCommandLeavesPublicationToTheOuterTransaction()
        {
            var steps = new List<string>();
            var queue = new OrderChangeQueue();
            var change = Change(BranchA, [StationA], hasUnrouted: false);
            var publisher = new RecordingPublisher(steps);
            using var services = CreateBehaviorServices(
                queue,
                publisher,
                new RecordingUnitOfWork(steps) { HasActiveTransaction = true });
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(change);
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Empty(steps);
            Assert.Empty(publisher.Published);
            Assert.Same(change, Assert.Single(queue.Drain()));
        }

        [Fact]
        public async Task APublisherFailureAfterCommitDoesNotFailTheCommittedCommand()
        {
            var steps = new List<string>();
            var queue = new OrderChangeQueue();
            var publisher = new RecordingPublisher(steps) { Failure = new InvalidOperationException("Hub unavailable.") };
            using var services = CreateBehaviorServices(queue, publisher, new RecordingUnitOfWork(steps));
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Change(BranchA, [StationA], hasUnrouted: false));
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Equal(["begin", "commit", "publish"], steps);
        }

        [Fact]
        public void ConnectionGroups_NeverMatchAnotherTenantOrBranch()
        {
            var connections = Connections();
            var change = Change(BranchA, [StationA], hasUnrouted: false);

            var recipients = Recipients(connections, TenantA, change);

            Assert.Equal(
                ["owner-a", "staff-a-branch-a-all", "staff-a-branch-a-station-a"],
                recipients);
        }

        [Fact]
        public void AnUnroutedOrderNotifiesEveryStationScopedStaffMemberOfItsBranchOnly()
        {
            var connections = Connections();
            var change = Change(BranchA, [], hasUnrouted: true);

            var recipients = Recipients(connections, TenantA, change);

            Assert.Equal(
                [
                    "owner-a",
                    "staff-a-branch-a-all",
                    "staff-a-branch-a-station-a",
                    "staff-a-branch-a-station-b",
                ],
                recipients);
        }

        [Fact]
        public void AMixedOrderNotifiesItsStationsAndTheUnroutedGroup()
        {
            var connections = Connections();
            var change = Change(BranchA, [StationA], hasUnrouted: true);

            var recipients = Recipients(connections, TenantA, change);

            Assert.Equal(
                [
                    "owner-a",
                    "staff-a-branch-a-all",
                    "staff-a-branch-a-station-a",
                    "staff-a-branch-a-station-b",
                ],
                recipients);
        }

        [Fact]
        public void AStationRoutedOrderDoesNotNotifyStaffAssignedToAnotherStation()
        {
            var connections = Connections();
            var change = Change(BranchA, [StationB], hasUnrouted: false);

            var recipients = Recipients(connections, TenantA, change);

            Assert.Equal(
                ["owner-a", "staff-a-branch-a-all", "staff-a-branch-a-station-b"],
                recipients);
        }

        [Fact]
        public async Task ThePublisherTargetsOnlyTheAuthenticatedTenantsGroupsAndSendsTheIdContract()
        {
            var hub = new FakeHubContext();
            var accessor = new StubTenantContextAccessor(TenantContext.Create(TenantA, "ref-a", true));
            var publisher = new SignalROrderChangePublisher(hub, accessor);
            var change = Change(BranchA, [StationA], hasUnrouted: false);

            await publisher.PublishAsync(change, default);

            var call = Assert.Single(hub.Sent.Sent);
            Assert.Equal("OrderChanged", call.Method);
            Assert.Equal(OrderHubGroups.ForChange(TenantA, change), call.Groups);
            Assert.DoesNotContain(call.Groups!, group => group.Contains(TenantB.ToString("D"), StringComparison.Ordinal));
            Assert.DoesNotContain(call.Groups!, group => group.Contains(BranchB.ToString("D"), StringComparison.Ordinal));
            var payload = Assert.IsType<OrderChangedEvent>(Assert.Single(call.Args!));
            Assert.Equal(change.OrderId, payload.OrderId);
            Assert.Equal(change.BranchId, payload.BranchId);
            Assert.Equal("Accepted", payload.Change);
            Assert.Equal("Accepted", payload.Status);
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> Connections()
        {
            var owner = new TenantAccountAccess(false, null, false);
            var staff = new TenantAccountAccess(true, "current", true);
            return new Dictionary<string, IReadOnlyList<string>>
            {
                ["owner-a"] = OrderHubGroups.ForConnection(TenantA, owner, null, null),
                ["staff-a-branch-a-all"] = OrderHubGroups.ForConnection(
                    TenantA, staff with { BranchId = BranchA }, BranchA, null),
                ["staff-a-branch-a-station-a"] = OrderHubGroups.ForConnection(
                    TenantA, staff with { BranchId = BranchA }, BranchA, [StationA]),
                ["staff-a-branch-a-station-b"] = OrderHubGroups.ForConnection(
                    TenantA, staff with { BranchId = BranchA }, BranchA, [StationB]),
                ["staff-a-branch-b"] = OrderHubGroups.ForConnection(
                    TenantA, staff with { BranchId = BranchB }, BranchB, null),
                ["owner-b"] = OrderHubGroups.ForConnection(TenantB, owner, null, null),
                ["staff-b-branch-a"] = OrderHubGroups.ForConnection(
                    TenantB, staff with { BranchId = BranchA }, BranchA, null),
            };
        }

        private static IReadOnlyList<string> Recipients(
            IReadOnlyDictionary<string, IReadOnlyList<string>> connections,
            Guid tenantId,
            OrderChange change)
        {
            var targetGroups = OrderHubGroups.ForChange(tenantId, change);
            return
            [
                .. connections
                    .Where(connection => connection.Value.Intersect(targetGroups).Any())
                    .Select(connection => connection.Key)
                    .OrderBy(name => name, StringComparer.Ordinal),
            ];
        }

        private static OrderChange Change(Guid branchId, IReadOnlyList<Guid> stationIds, bool hasUnrouted) =>
            new(
                Guid.Parse("99999999-9999-9999-9999-999999999999"),
                branchId,
                OrderChangeKind.Accepted,
                OrderStatus.Accepted.ToString(),
                stationIds,
                hasUnrouted);

        private static ServiceProvider CreateBehaviorServices(
            IOrderChangeQueue queue,
            IOrderChangePublisher publisher,
            ITenantUnitOfWork unitOfWork) =>
            new ServiceCollection()
                .AddSingleton(unitOfWork)
                .AddSingleton(queue)
                .AddSingleton(publisher)
                .BuildServiceProvider();

        private static Order OrderWithStations(params Guid?[] stationIds) =>
            Order.Create(
                Guid.Parse("77777777-7777-7777-7777-777777777777"),
                BranchA,
                Guid.Parse("88888888-8888-8888-8888-888888888888"),
                1,
                new DateOnly(2026, 11, 22),
                OrderServiceType.DineIn,
                OrderSource.Guest,
                "Guest Amber Acorn",
                null,
                null,
                "Abcdefghijklmnopqrstuv",
                "order-change-test",
                null,
                Now,
                Now.AddMinutes(5),
                [.. stationIds.Select((stationId, index) => OrderItem.Create(
                    Guid.CreateVersion7(),
                    index + 1,
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    stationId,
                    "Latte",
                    "Regular",
                    4.50m,
                    1,
                    [],
                    Now,
                    null))],
                null);

        private sealed record TestTenantCommand : ICommand, ITenantTransactionalCommand;

        private sealed class RecordingUnitOfWork(List<string> steps) : ITenantUnitOfWork
        {
            public bool HasActiveTransaction { get; init; }

            public Task BeginTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("begin");
                return Task.CompletedTask;
            }

            public Task CommitTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("commit");
                return Task.CompletedTask;
            }

            public Task RollbackTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("rollback");
                return Task.CompletedTask;
            }
        }

        private sealed class RecordingPublisher(List<string> steps) : IOrderChangePublisher
        {
            public List<OrderChange> Published { get; } = [];

            public Exception? Failure { get; init; }

            public Task PublishAsync(OrderChange change, CancellationToken cancellationToken)
            {
                steps.Add("publish");
                Published.Add(change);
                if (Failure is not null)
                {
                    throw Failure;
                }

                return Task.CompletedTask;
            }
        }

        private sealed class StubTenantContextAccessor(TenantContext context) : ITenantContextAccessor
        {
            public TenantContext GetRequired() => context;
        }

        private sealed class FakeHubContext : IHubContext<OrderHub>
        {
            private readonly FakeHubClients clients = new();

            public IHubClients Clients => clients;

            public IGroupManager Groups => throw new NotSupportedException();

            public FakeHubClients Sent => clients;
        }

        private sealed class FakeHubClients : IHubClients
        {
            public List<SentCall> Sent { get; } = [];

            public IClientProxy All => Proxy("all");

            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy("all-except");

            public IClientProxy Client(string connectionId) => Proxy("client");

            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy("clients");

            public IClientProxy Group(string groupName) => Proxy("group");

            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
                Proxy("group-except");

            public IClientProxy Groups(IReadOnlyList<string> groupNames) => new FakeClientProxy(this, groupNames);

            public IClientProxy User(string userId) => Proxy("user");

            public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy("users");

            private IClientProxy Proxy(string kind) => new FakeClientProxy(this, null, kind);
        }

        private sealed class FakeClientProxy(
            FakeHubClients owner,
            IReadOnlyList<string>? groups,
            string? kind = null) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[]? args, CancellationToken cancellationToken = default)
            {
                owner.Sent.Add(new SentCall(groups, kind, method, args));
                return Task.CompletedTask;
            }
        }

        private sealed record SentCall(
            IReadOnlyList<string>? Groups,
            string? Kind,
            string Method,
            object?[]? Args);
    }
}
