using System.Runtime.CompilerServices;
using CafeHub.Application.Abstractions.Behaviors;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Tenancy;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class OrderPushBehaviorTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid OrderId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid BranchId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        private static readonly Guid StationId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        private static readonly WebPushOptions Enabled = new(true, "mailto:alerts@cafehub.test", "public-key", "private-key");

        [Fact]
        public async Task ACommittedCommandEnqueuesThePendingPushAfterTheCommit()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps);
            using var services = CreateServices(queue, dispatcher, new RecordingUnitOfWork(steps), Enabled);
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Equal(["begin", "commit", "enqueue"], steps);
            var delivery = Assert.Single(dispatcher.Enqueued);
            Assert.Equal(TenantId, delivery.TenantId);
            Assert.Equal(OrderId, delivery.OrderId);
            Assert.Equal(BranchId, delivery.BranchId);
            Assert.Equal([StationId], delivery.StationIds);
            Assert.False(delivery.HasUnroutedItems);
            Assert.Empty(queue.Enqueued);
        }

        [Fact]
        public async Task AFailedCommandNeverEnqueuesAPushAndClearsThePendingQueue()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps);
            using var services = CreateServices(queue, dispatcher, new RecordingUnitOfWork(steps), Enabled);
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Failure(Error.Conflict("Test.Conflict", "Conflict.")));
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsFailure);
            Assert.Equal(["begin", "rollback"], steps);
            Assert.Empty(dispatcher.Enqueued);
            Assert.Empty(queue.Enqueued);
        }

        [Fact]
        public async Task AThrowingCommandNeverEnqueuesAPushAndClearsThePendingQueue()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps);
            using var services = CreateServices(queue, dispatcher, new RecordingUnitOfWork(steps), Enabled);
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                throw new InvalidOperationException("Handler failed.");
            };

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => behavior.Handle(new TestTenantCommand(), next, default));

            Assert.Equal(["begin", "rollback"], steps);
            Assert.Empty(dispatcher.Enqueued);
            Assert.Empty(queue.Enqueued);
        }

        [Fact]
        public async Task DisabledWebPushLeavesCommittedOrdersSuccessfulWithoutAnEnqueue()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps);
            using var services = CreateServices(
                queue,
                dispatcher,
                new RecordingUnitOfWork(steps),
                new WebPushOptions(false, null, null, null));
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Equal(["begin", "commit"], steps);
            Assert.Empty(dispatcher.Enqueued);
        }

        [Fact]
        public async Task AFullQueueAndAFailingEnqueueNeverFailTheCommittedCommand()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps) { Result = false };
            using var services = CreateServices(queue, dispatcher, new RecordingUnitOfWork(steps), Enabled);
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Success());
            };

            var fullResult = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(fullResult.IsSuccess);
            Assert.Equal(["begin", "commit", "enqueue"], steps);
            Assert.Single(dispatcher.Enqueued);

            dispatcher.Failure = new InvalidOperationException("Dispatcher failed.");
            steps.Clear();
            next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Success());
            };

            var failingResult = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(failingResult.IsSuccess);
            Assert.Equal(["begin", "commit", "enqueue"], steps);
        }

        [Fact]
        public async Task ANestedCommandLeavesPushEnqueueingToTheOuterTransaction()
        {
            var steps = new List<string>();
            var queue = new RecordingOrderPushQueue();
            var dispatcher = new RecordingDispatcher(steps);
            using var services = CreateServices(
                queue,
                dispatcher,
                new RecordingUnitOfWork(steps) { HasActiveTransaction = true },
                Enabled);
            var behavior = new TenantTransactionBehavior<TestTenantCommand, Result>(services);
            RequestHandlerDelegate<Result> next = _ =>
            {
                queue.Enqueue(Notification());
                return Task.FromResult(Result.Success());
            };

            var result = await behavior.Handle(new TestTenantCommand(), next, default);

            Assert.True(result.IsSuccess);
            Assert.Empty(steps);
            Assert.Empty(dispatcher.Enqueued);
            Assert.Single(queue.Enqueued);
        }

        private static ServiceProvider CreateServices(
            IOrderPushQueue queue,
            IOrderPushDispatcher dispatcher,
            ITenantUnitOfWork unitOfWork,
            WebPushOptions options) =>
            new ServiceCollection()
                .AddSingleton(unitOfWork)
                .AddSingleton(queue)
                .AddSingleton(dispatcher)
                .AddSingleton(options)
                .AddSingleton<ITenantContextAccessor>(new StubTenantContextAccessor(
                    TenantContext.Create(TenantId, "tenant-secret-reference", true)))
                .BuildServiceProvider();

        private static OrderPushNotification Notification() =>
            new(OrderId, BranchId, [StationId], HasUnroutedItems: false);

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

        private sealed class RecordingDispatcher(List<string> steps) : IOrderPushDispatcher
        {
            public List<OrderPushDelivery> Enqueued { get; } = [];

            public bool Result { get; init; } = true;

            public Exception? Failure { get; set; }

            public bool TryEnqueue(OrderPushDelivery delivery)
            {
                steps.Add("enqueue");
                Enqueued.Add(delivery);
                if (Failure is not null)
                {
                    throw Failure;
                }

                return Result;
            }

            public async IAsyncEnumerable<OrderPushDelivery> ReadAllAsync(
                [EnumeratorCancellation] CancellationToken cancellationToken)
            {
                await Task.CompletedTask;
                yield break;
            }
        }

        private sealed class StubTenantContextAccessor(TenantContext context) : ITenantContextAccessor
        {
            public TenantContext GetRequired() => context;
        }
    }
}
