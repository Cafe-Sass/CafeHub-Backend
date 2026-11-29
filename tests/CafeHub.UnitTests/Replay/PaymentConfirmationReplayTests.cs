using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Billing;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.Contracts;
using CafeHub.Application.Identity;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Replay
{
    public sealed class PaymentConfirmationReplayTests
    {
        private const string Reference = "Abcdefghijklmnopqrstuv";
        private const string Key = "cash-key-0001";

        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid TableId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T10:00:00Z");

        [Fact]
        public async Task ARepeatedConfirmationWithTheSameKeyPersistsOnePayment()
        {
            var store = new FakePaymentStore();
            store.SeedOpenBill(AcceptedOrder(10.00m));
            var bills = new FakeBillStore();
            var receipts = new FakeReceiptIssuer();
            var handler = CreateHandler(store, bills, receipts);

            var first = await handler.Handle(Cash(10.00m), default);
            var second = await handler.Handle(Cash(10.00m), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.True(second.IsSuccess, second.Error?.Code);
            Assert.Equal(first.Value!.PaymentId, second.Value!.PaymentId);
            var payment = Assert.Single(store.Payments);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(10.00m, payment.Amount);
            Assert.Single(bills.Closed);
            Assert.Single(receipts.Issued);
        }

        [Fact]
        public async Task AConcurrentDuplicateInsertReturnsTheStoredPaymentWithoutASecondRecord()
        {
            var store = new FakePaymentStore { ConcurrentWinnerCommitted = true };
            store.SeedOpenBill(AcceptedOrder(10.00m));
            var bills = new FakeBillStore();
            var receipts = new FakeReceiptIssuer();
            var handler = CreateHandler(store, bills, receipts);

            var result = await handler.Handle(Cash(10.00m), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var payment = Assert.Single(store.Payments);
            Assert.Equal(payment.Id, result.Value!.PaymentId);
            Assert.Equal(Key, payment.IdempotencyKey);
            Assert.Single(bills.Closed);
            Assert.Single(receipts.Issued);
        }

        [Fact]
        public async Task ARetryAfterBillCompletionFailedKeepsOnePayment()
        {
            var store = new FakePaymentStore();
            store.SeedOpenBill(AcceptedOrder(10.00m));
            var bills = new FakeBillStore { CloseFailures = 1 };
            var receipts = new FakeReceiptIssuer();
            var handler = CreateHandler(store, bills, receipts);

            var first = await handler.Handle(Cash(10.00m), default);
            var retry = await handler.Handle(Cash(10.00m), default);

            Assert.True(first.IsFailure);
            Assert.Equal(BillingErrors.BillClosed().Code, first.Error!.Code);
            Assert.True(retry.IsSuccess, retry.Error?.Code);
            Assert.Single(store.Payments);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(1, bills.CloseAttempts);
            Assert.Empty(receipts.Issued);
        }

        private static ConfirmCashPaymentCommandHandler CreateHandler(
            FakePaymentStore store,
            FakeBillStore bills,
            FakeReceiptIssuer receipts) =>
            new(
                store,
                bills,
                receipts,
                new FakeTenantUser(),
                new FixedClock());

        private static ConfirmCashPaymentCommand Cash(decimal amount) =>
            new() { BillId = BillId, Amount = amount, IdempotencyKey = Key };

        private static Guid BillId =>
            Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static Order AcceptedOrder(decimal lineTotal)
        {
            var order = Order.Create(
                Guid.CreateVersion7(),
                BranchId,
                TableId,
                1,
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
                        lineTotal,
                        1,
                        [],
                        Now.AddMinutes(-5),
                        null),
                ],
                null);
            order.Accept(UserId, Now);
            return order;
        }

        private sealed class FixedClock : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeTenantUser : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => PaymentConfirmationReplayTests.UserId;

            public Guid? TenantId => BranchId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => PaymentConfirmationReplayTests.BranchId;

            public TenantAccountAccess? AccountAccess { get; } = new(false, "1", true);
        }

        private sealed class FakeReceiptIssuer : IReceiptIssuer
        {
            public List<Guid> Issued { get; } = [];

            public Task<Result> IssueAsync(
                Bill bill,
                IReadOnlyList<Order> acceptedOrders,
                IReadOnlyList<Payment> payments,
                Guid actorId,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                if (!Issued.Contains(bill.Id))
                {
                    Issued.Add(bill.Id);
                }

                return Task.FromResult(Result.Success());
            }
        }

        private sealed class FakeBillStore : IBillStore
        {
            public int CloseAttempts { get; private set; }

            public int CloseFailures { get; init; }

            public List<Bill> Closed { get; } = [];

            public Task<Result<Bill>> ResolveOpenBillAsync(
                Guid branchId,
                Guid? tableId,
                DateTimeOffset now,
                Guid? actorId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The confirmation flow never opens a bill.");

            public Task<BillSettlement?> FindForCloseAsync(
                Guid? branchId,
                Guid billId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The confirmation flow never re-reads a bill for closing.");

            public Task<Result> SaveCloseAsync(
                Bill bill,
                decimal remainingAmount,
                Guid actorId,
                CancellationToken cancellationToken)
            {
                CloseAttempts++;
                if (CloseFailures > 0)
                {
                    return Task.FromResult(Result.Failure(Error.Failure(
                        BillingErrors.BillClosed().Code, "The bill close lost a race.")));
                }

                Closed.Add(bill);
                return Task.FromResult(Result.Success());
            }
        }

        private sealed class FakePaymentStore : IPaymentStore
        {
            private readonly Bill bill = Bill.Create(
                BillId, BranchId, TableId, Reference, Now, null);
            private readonly List<Order> acceptedOrders = [];
            private readonly List<Payment> payments = [];
            private Payment? concurrentWinner;

            public bool ConcurrentWinnerCommitted { get; init; }

            public int AddCalls { get; private set; }

            public IReadOnlyList<Payment> Payments => payments;

            public void SeedOpenBill(params Order[] orders)
            {
                acceptedOrders.AddRange(orders);
            }

            public Task<BillSettlement?> FindSettlementAsync(
                Guid? branchId,
                Guid billId,
                CancellationToken cancellationToken) =>
                Task.FromResult<BillSettlement?>(
                    billId == bill.Id
                        ? new BillSettlement(bill, acceptedOrders.ToList(), payments.ToList())
                        : null);

            public Task<BillSettlement?> FindForProofAsync(
                string billReference,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The confirmation flow never reads a proof.");

            public Task<PaymentReview?> FindReviewAsync(
                Guid? branchId,
                Guid paymentId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The cash flow never reads a review.");

            public Task<Result<Payment>> AddProofAsync(
                Payment payment,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The cash flow never adds a proof.");

            public Task<Result<Payment>> SaveReviewAsync(
                Payment payment,
                string? rejectionReason,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The cash flow never saves a review.");

            public Task<Result<Payment>> AddAsync(Payment payment, CancellationToken cancellationToken)
            {
                AddCalls++;
                if (ConcurrentWinnerCommitted)
                {
                    concurrentWinner = Payment.ConfirmCash(
                        Guid.CreateVersion7(),
                        bill.Id,
                        null,
                        payment.Amount,
                        UserId,
                        payment.IdempotencyKey,
                        Now,
                        UserId);
                    payments.Add(concurrentWinner);
                    return Task.FromResult(Result.Success(concurrentWinner));
                }

                payments.Add(payment);
                return Task.FromResult(Result.Success(payment));
            }
        }
    }
}
