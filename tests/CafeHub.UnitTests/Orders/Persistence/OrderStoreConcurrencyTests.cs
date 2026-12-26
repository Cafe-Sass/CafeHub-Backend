using System.Data;
using CafeHub.Application.Idempotency;
using CafeHub.Application.Orders;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace CafeHub.UnitTests.Orders.Persistence
{
    public sealed class OrderStoreConcurrencyTests
    {
        private const string IdempotencyIndex = "uq_orders_branch_idempotency_key";
        private const string PublicReferenceIndex = "uq_orders_public_reference";
        private const string OrderNumberIndex = "uq_orders_branch_business_date_number";
        private const string IdempotencyKey = "idempotency-key-1234";
        private const string PublicReference = "Abcdefghijklmnopqrstuv";

        private static readonly Guid BranchId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        private static readonly Guid TableId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid SizeId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-23T10:00:00Z");

        [Fact]
        public async Task Add_AConcurrentSameBodyWinnerReturnsTheStoredReplayAndClearsPendingRows()
        {
            var stored = CreateOrder(42, new string('a', 64));
            await using var context = Stub(stored).CreateContext(new ThrowUniqueViolation());
            var store = new OrderStore(context);

            var result = await store.AddAsync(CreateOrder(7, new string('a', 64)), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.True(result.Value.AlreadyExisted);
            Assert.Equal(stored.OrderNumber, result.Value.Result.OrderNumber);
            Assert.Equal(stored.PublicReference, result.Value.Result.PublicReference);
            Assert.Equal(stored.Status.ToString(), result.Value.Result.Status);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        [Fact]
        public async Task Add_AConcurrentDifferentBodyUnderTheSameKeyIsRefusedAndClearsPendingRows()
        {
            var stored = CreateOrder(42, new string('a', 64));
            await using var context = Stub(stored).CreateContext(new ThrowUniqueViolation());
            var store = new OrderStore(context);

            var result = await store.AddAsync(CreateOrder(7, new string('b', 64)), default);

            Assert.True(result.IsFailure);
            Assert.Equal(IdempotencyErrors.KeyReusedCode, result.Error!.Code);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        [Fact]
        public async Task Add_AConcurrentPublicReferenceCollisionReturnsReferenceConflict()
        {
            await using var context = new TenantCommandStub((_, _) => throw new NotSupportedException())
                .CreateContext(new ThrowUniqueViolation(PublicReferenceIndex));
            var store = new OrderStore(context);

            var result = await store.AddAsync(CreateOrder(7, new string('a', 64)), default);

            Assert.True(result.IsFailure);
            Assert.Equal(OrdersErrors.ReferenceConflictCode, result.Error!.Code);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        [Fact]
        public async Task Add_AConcurrentOrderNumberCollisionReturnsOrderNumberConflict()
        {
            await using var context = new TenantCommandStub((_, _) => throw new NotSupportedException())
                .CreateContext(new ThrowUniqueViolation(OrderNumberIndex));
            var store = new OrderStore(context);

            var result = await store.AddAsync(CreateOrder(7, new string('a', 64)), default);

            Assert.True(result.IsFailure);
            Assert.Equal(OrdersErrors.OrderNumberConflictCode, result.Error!.Code);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        [Fact]
        public async Task Add_AStoredOrderThatCannotBeFoundRefusesTheIdempotencyReplay()
        {
            await using var context = new TenantCommandStub((_, _) => IdempotencyTable())
                .CreateContext(new ThrowUniqueViolation());
            var store = new OrderStore(context);

            var result = await store.AddAsync(CreateOrder(7, new string('a', 64)), default);

            Assert.True(result.IsFailure);
            Assert.Equal(IdempotencyErrors.KeyReusedCode, result.Error!.Code);
            Assert.Empty(context.ChangeTracker.Entries());
        }

        [Fact]
        public async Task Add_ANewOrderReturnsTheInsertedResultAsNotReplayed()
        {
            var order = CreateOrder(7, new string('a', 64));
            await using var context = new TenantCommandStub((_, _) => throw new NotSupportedException())
                .CreateContext(new SuppressSave());
            var store = new OrderStore(context);

            var result = await store.AddAsync(order, default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.False(result.Value.AlreadyExisted);
            Assert.Equal(order.OrderNumber, result.Value.Result.OrderNumber);
            Assert.Equal(order.PublicReference, result.Value.Result.PublicReference);
            Assert.Equal(order.Status.ToString(), result.Value.Result.Status);
            Assert.Single(context.Orders.Local);
        }

        private static TenantCommandStub Stub(Order stored) =>
            new((command, _) =>
            {
                if (command.CommandText.Contains("FROM orders", StringComparison.Ordinal))
                {
                    return IdempotencyRow(stored);
                }

                throw new NotSupportedException("The order insert path only reads the idempotency lookup.");
            });

        private static DataTable IdempotencyTable()
        {
            var table = new DataTable();
            table.Columns.Add("RequestHash", typeof(string));
            table.Columns.Add("OrderNumber", typeof(int));
            table.Columns.Add("PublicReference", typeof(string));
            table.Columns.Add("Status", typeof(string));
            table.Columns.Add("TotalAmount", typeof(decimal));
            table.Columns.Add("ResponseDeadline", typeof(DateTimeOffset));
            return table;
        }

        private static DataTable IdempotencyRow(Order stored)
        {
            var table = IdempotencyTable();
            table.Rows.Add(
                stored.RequestHash,
                stored.OrderNumber,
                stored.PublicReference,
                stored.Status.ToString(),
                stored.TotalAmount,
                stored.ResponseDeadline);
            return table;
        }

        private static Order CreateOrder(int orderNumber, string requestHash) =>
            Order.Create(
                Guid.CreateVersion7(),
                BranchId,
                TableId,
                orderNumber,
                new DateOnly(2026, 12, 23),
                OrderServiceType.DineIn,
                OrderSource.Guest,
                "Sara",
                "device-identifier-0001",
                null,
                PublicReference,
                IdempotencyKey,
                requestHash,
                Now,
                Now.AddMinutes(5),
                [
                    OrderItem.Create(
                        Guid.CreateVersion7(),
                        1,
                        ProductId,
                        SizeId,
                        Guid.Parse("44444444-4444-4444-4444-444444444444"),
                        "Latte",
                        "Large",
                        10m,
                        1,
                        [],
                        Now,
                        null),
                ],
                null);

        private static DbUpdateException UniqueViolation(string constraint) =>
            new("Fixture duplicate unique value.", new PostgresException(
                "Fixture collision.", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
                constraintName: constraint));

        private sealed class ThrowUniqueViolation(string constraint = IdempotencyIndex) : SaveChangesInterceptor
        {
            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default) =>
                throw UniqueViolation(constraint);
        }

        private sealed class SuppressSave : SaveChangesInterceptor
        {
            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }
}
