using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Billing;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.Contracts;
using CafeHub.Application.Identity;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Replay
{
    public sealed class ReceiptCreationReplayTests
    {
        private const string Reference = "Abcdefghijklmnopqrstuv";
        private const string Key = "cash-key-0002";

        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid TableId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid BillId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T11:00:00Z");

        [Fact]
        public async Task ARepeatedConfirmationIssuesOneReceipt()
        {
            var store = new FakePaymentStore();
            store.SeedOpenBill(AcceptedOrder());
            var receipts = new FakeReceiptIssuer();
            var handler = CreateHandler(store, receipts);

            var first = await handler.Handle(Cash(), default);
            var second = await handler.Handle(Cash(), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.True(second.IsSuccess, second.Error?.Code);
            var receipt = Assert.Single(receipts.Issued);
            Assert.Equal(BillId, receipt.BillId);
            Assert.Equal(1, receipts.Attempts);
        }

        [Fact]
        public async Task AConcurrentDuplicateConfirmationIssuesOneReceipt()
        {
            var store = new FakePaymentStore { ConcurrentWinnerCommitted = true };
            store.SeedOpenBill(AcceptedOrder());
            var receipts = new FakeReceiptIssuer();
            var handler = CreateHandler(store, receipts);

            var result = await handler.Handle(Cash(), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Single(receipts.Issued);
            Assert.Single(store.Payments);
        }

        [Fact]
        public async Task ARetryAfterTheReceiptStepFailedDoesNotIssueASecondReceipt()
        {
            var store = new FakePaymentStore();
            store.SeedOpenBill(AcceptedOrder());
            var receipts = new FakeReceiptIssuer { FailNext = true };
            var handler = CreateHandler(store, receipts);

            var first = await handler.Handle(Cash(), default);
            var retry = await handler.Handle(Cash(), default);

            Assert.True(first.IsFailure);
            Assert.True(retry.IsSuccess, retry.Error?.Code);
            Assert.Equal(1, receipts.Attempts);
            Assert.Empty(receipts.Issued);
            Assert.Single(store.Payments);
        }

        private static ConfirmCashPaymentCommandHandler CreateHandler(
            FakePaymentStore store,
            FakeReceiptIssuer receipts) =>
            new(
                store,
                new FakeBillStore(),
                receipts,
                new FakeTenantUser(),
                new FixedClock());

        private static ConfirmCashPaymentCommand Cash() =>
            new() { BillId = BillId, Amount = 10.00m, IdempotencyKey = Key };

        private static Order AcceptedOrder()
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
                        10.00m,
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

            public Guid? UserId => ReceiptCreationReplayTests.UserId;

            public Guid? TenantId => BranchId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => null;

            public TenantAccountAccess? AccountAccess { get; } = new(false, "1", true);
        }

        private sealed class FakeReceiptIssuer : IReceiptIssuer
        {
            public bool FailNext { get; init; }

            private bool failed;

            public int Attempts { get; private set; }

            public List<Receipt> Issued { get; } = [];

            public Task<Result> IssueAsync(
                Bill bill,
                IReadOnlyList<Order> acceptedOrders,
                IReadOnlyList<Payment> payments,
                Guid actorId,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                Attempts++;
                if (FailNext && !failed)
                {
                    failed = true;
                    return Task.FromResult(Result.Failure(
                        Error.Failure("Printing.Unavailable", "The receipt could not be rendered.")));
                }

                if (!Issued.Any(receipt => receipt.BillId == bill.Id))
                {
                    Issued.Add(Receipt.Issue(
                        Guid.CreateVersion7(),
                        bill.Id,
                        bill.BranchId,
                        "R-20261129-1",
                        now,
                        payments.Sum(payment => payment.Amount),
                        payments.Sum(payment => payment.Amount),
                        0m,
                        [
                            ReceiptLine.Create(
                                Guid.CreateVersion7(),
                                1,
                                "Sara",
                                "Latte",
                                "Regular",
                                null,
                                1,
                                10.00m,
                                10.00m,
                                now,
                                null),
                        ],
                        [ReceiptPayment.Create(Guid.CreateVersion7(), PaymentMethod.Cash, 10.00m, now, now)],
                        null));
                }

                return Task.FromResult(Result.Success());
            }
        }

        private sealed class FakeBillStore : IBillStore
        {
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
                throw new NotSupportedException("The confirmation flow never re-reads a bill.");

            public Task<Result> SaveCloseAsync(
                Bill bill,
                decimal remainingAmount,
                Guid actorId,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());
        }

        private sealed class FakePaymentStore : IPaymentStore
        {
            private readonly Bill bill = Bill.Create(BillId, BranchId, TableId, Reference, Now, null);
            private readonly List<Order> acceptedOrders = [];
            private readonly List<Payment> payments = [];

            public bool ConcurrentWinnerCommitted { get; init; }

            public IReadOnlyList<Payment> Payments => payments;

            public void SeedOpenBill(params Order[] orders) => acceptedOrders.AddRange(orders);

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
                throw new NotSupportedException("The confirmation flow never reads a review.");

            public Task<Result<Payment>> AddProofAsync(
                Payment payment,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The confirmation flow never adds a proof.");

            public Task<Result<Payment>> SaveReviewAsync(
                Payment payment,
                string? rejectionReason,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The confirmation flow never saves a review.");

            public Task<Result<Payment>> AddAsync(Payment payment, CancellationToken cancellationToken)
            {
                if (ConcurrentWinnerCommitted)
                {
                    var winner = Payment.ConfirmCash(
                        Guid.CreateVersion7(),
                        bill.Id,
                        null,
                        payment.Amount,
                        UserId,
                        payment.IdempotencyKey,
                        Now,
                        UserId);
                    payments.Add(winner);
                    return Task.FromResult(Result.Success(winner));
                }

                payments.Add(payment);
                return Task.FromResult(Result.Success(payment));
            }
        }
    }
}
