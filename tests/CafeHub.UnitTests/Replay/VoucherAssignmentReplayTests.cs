using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Billing.Contracts;
using CafeHub.Application.Identity;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Commands;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.Printing.Contracts;
using CafeHub.Application.Stations.Contracts;
using CafeHub.Application.Wifi.Contracts;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Metrics;
using MediatR;

namespace CafeHub.UnitTests.Replay
{
    public sealed class VoucherAssignmentReplayTests
    {
        private const string Reference = "Abcdefghijklmnopqrstuv";

        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid TableId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid BillId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid UserId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T13:00:00Z");

        [Fact]
        public async Task ARepeatedAcceptIssuesOneVoucher()
        {
            var vouchers = new FakeWifiVoucherStore();
            var store = new FakeDecisionStore();
            var handler = CreateHandler(store, vouchers);

            var first = await handler.Handle(new AcceptOrderCommand(store.OrderId), default);
            var second = await handler.Handle(new AcceptOrderCommand(store.OrderId), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.True(second.IsFailure);
            Assert.Equal(1, vouchers.IssueCalls);
            Assert.Equal(1, vouchers.Assigned.Count);
            Assert.Equal(1, store.Commits);
        }

        [Fact]
        public async Task AConcurrentAcceptIssuesOneVoucher()
        {
            var vouchers = new FakeWifiVoucherStore();
            var store = new FakeDecisionStore { ConcurrentWinnerAccepted = true };
            vouchers.SeedAssignment(store.OrderId);
            var handler = CreateHandler(store, vouchers);

            var result = await handler.Handle(new AcceptOrderCommand(store.OrderId), default);

            Assert.True(result.IsFailure);
            Assert.Equal(0, vouchers.IssueCalls);
            Assert.Single(vouchers.Assigned);
            Assert.Equal(0, store.Commits);
        }

        [Fact]
        public async Task ARetryAfterTheVoucherStepFailedIssuesOneVoucher()
        {
            var vouchers = new FakeWifiVoucherStore { FailNext = true };
            var store = new FakeDecisionStore();
            var handler = CreateHandler(store, vouchers);

            var first = await handler.Handle(new AcceptOrderCommand(store.OrderId), default);
            Assert.True(first.IsFailure);
            Assert.Empty(vouchers.Assigned);

            store.Rollback();
            var retry = await handler.Handle(new AcceptOrderCommand(store.OrderId), default);

            Assert.True(retry.IsSuccess, retry.Error?.Code);
            Assert.Equal(2, vouchers.IssueCalls);
            Assert.Single(vouchers.Assigned);
        }

        private static AcceptOrderCommandHandler CreateHandler(
            FakeDecisionStore store,
            FakeWifiVoucherStore vouchers) =>
            new(
                new FakeSender(),
                store,
                new FakeBillStore(),
                vouchers,
                new FakeTenantUser(),
                new FakeStationScope(),
                new FixedClock(),
                new FakeAuditWriter(),
                new FakePrintJobQueue(),
                new ApplicationMetrics());

        private static Order PendingOrder() =>
            Order.Create(
                Guid.CreateVersion7(),
                BranchId,
                TableId,
                3,
                new DateOnly(2026, 11, 29),
                OrderServiceType.DineIn,
                OrderSource.Guest,
                "Sara",
                "device-identifier-0001",
                null,
                Reference,
                "idempotency-key",
                null,
                Now.AddMinutes(-5),
                Now.AddMinutes(5),
                [
                    OrderItem.Create(
                        Guid.CreateVersion7(),
                        1,
                        Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        null,
                        "Latte",
                        "Regular",
                        10.00m,
                        1,
                        [],
                        Now.AddMinutes(-5),
                        null),
                ],
                null);

        private sealed class FixedClock : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeTenantUser : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => VoucherAssignmentReplayTests.UserId;

            public Guid? TenantId => BranchId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => null;

            public TenantAccountAccess? AccountAccess { get; } = new(false, "1", true);
        }

        private sealed class FakeStationScope : IStationScope
        {
            public Task<IReadOnlyList<Guid>?> GetVisibleStationIdsAsync(
                Guid userId, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<Guid>?>(null);
        }

        private sealed class FakeAuditWriter : ITenantAuditWriter
        {
            public Task<Result> WriteAsync(TenantAuditEntry entry, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());
        }

        private sealed class FakePrintJobQueue : IPrintJobQueue
        {
            public Task EnqueueOrderTicketAsync(Order order, CancellationToken cancellationToken) =>
                Task.CompletedTask;

            public Task EnqueueReceiptAsync(
                Receipt receipt, CancellationToken cancellationToken) =>
                Task.CompletedTask;
        }

        private sealed class FakeSender : ISender
        {
            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                Task.FromResult((TResponse)(object)Result.Success<IReadOnlyList<Guid>>(Array.Empty<Guid>()));

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest =>
                Task.CompletedTask;

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                Task.FromResult<object?>(null);

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The handler does not stream requests.");

            public IAsyncEnumerable<object?> CreateStream(
                object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The handler does not stream requests.");
        }

        private sealed class FakeBillStore : IBillStore
        {
            private readonly Bill bill = Bill.Create(BillId, BranchId, TableId, Reference, Now, null);

            public Task<Result<Bill>> ResolveOpenBillAsync(
                Guid branchId,
                Guid? tableId,
                DateTimeOffset now,
                Guid? actorId,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(bill));

            public Task<BillSettlement?> FindForCloseAsync(
                Guid? branchId,
                Guid billId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never closes a bill.");

            public Task<Result> SaveCloseAsync(
                Bill bill,
                decimal remainingAmount,
                Guid actorId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never closes a bill.");
        }

        private sealed class FakeWifiVoucherStore : IWifiVoucherStore
        {
            private readonly List<Guid> assigned = [];

            public bool FailNext { get; init; }

            private bool failed;

            public int IssueCalls { get; private set; }

            public IReadOnlyList<Guid> Assigned => assigned;

            public void SeedAssignment(Guid orderId) => assigned.Add(orderId);

            public Task<Result> IssueForOrderAsync(
                Order order, Guid? actorUserId, CancellationToken cancellationToken)
            {
                IssueCalls++;
                if (FailNext && !failed)
                {
                    failed = true;
                    return Task.FromResult(Result.Failure(
                        Error.Failure("Wifi.VoucherUnavailable", "No voucher is available.")));
                }

                if (!assigned.Contains(order.Id))
                {
                    assigned.Add(order.Id);
                }

                return Task.FromResult(Result.Success());
            }

            public Task<bool> HasAvailableAsync(
                Guid packageId, CancellationToken cancellationToken) =>
                Task.FromResult(true);

            public Task<IReadOnlySet<string>> FindExistingCodesAsync(
                Guid packageId,
                IReadOnlyCollection<string> codes,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never imports vouchers.");

            public Task<Result> InsertImportedAsync(
                Guid packageId,
                IReadOnlyList<WifiVoucher> vouchers,
                WifiVoucherImportResult counts,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never imports vouchers.");

            public Task<WifiVoucherSummary> GetSummaryAsync(
                Guid packageId, CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never reads voucher counts.");

            public Task<Result> VoidAsync(
                Guid packageId, string code, Guid actorUserId, CancellationToken cancellationToken) =>
                throw new NotSupportedException("Accepting an order never voids vouchers.");
        }

        private sealed class FakeDecisionStore : IOrderDecisionStore
        {
            public Guid OrderId { get; } = Guid.CreateVersion7();

            private bool accepted;

            public bool ConcurrentWinnerAccepted { get; init; }

            public int Commits { get; private set; }

            public void Rollback() => accepted = false;

            public Task<Order?> FindDecisionTargetAsync(
                Guid? branchId, Guid orderId, CancellationToken cancellationToken)
            {
                if (orderId != OrderId)
                {
                    return Task.FromResult<Order?>(null);
                }

                var order = PendingOrder();
                if (accepted || ConcurrentWinnerAccepted)
                {
                    order.Accept(UserId, Now);
                }

                return Task.FromResult<Order?>(order);
            }

            public Task<Result<OrderStatus>> SaveDecisionAsync(
                Order order, CancellationToken cancellationToken)
            {
                if (ConcurrentWinnerAccepted)
                {
                    return Task.FromResult(Result.Failure<OrderStatus>(
                        OrdersErrors.StatusConflict(OrderStatus.Accepted)));
                }

                accepted = true;
                Commits++;
                return Task.FromResult(Result.Success(order.Status));
            }
        }
    }
}
