using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Idempotency;
using CafeHub.Application.Identity;
using CafeHub.Application.Inventory;
using CafeHub.Application.Inventory.Commands;
using CafeHub.Application.Inventory.Contracts;
using CafeHub.Application.Inventory.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;

namespace CafeHub.UnitTests.Replay
{
    public sealed class StockMovementReplayTests
    {
        private const string Key = "movement-key-1";

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid BranchId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        private static readonly Guid ItemId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        private static readonly DateTimeOffset Now = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task ARepeatedCommandWritesOneMovement()
        {
            var store = new FakeStore();
            var handler = CreateHandler(store);

            var first = await handler.Handle(Command(), default);
            var second = await handler.Handle(Command(), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.True(second.IsSuccess, second.Error?.Code);
            Assert.Equal(Assert.Single(first.Value!).Id, Assert.Single(second.Value!).Id);
            Assert.Equal(1, store.Writes);
        }

        [Fact]
        public async Task AConcurrentDuplicateKeyReturnsTheStoredMovement()
        {
            var store = new FakeStore();
            store.Seed(Command());
            var handler = CreateHandler(store);

            var result = await handler.Handle(Command(), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var response = Assert.Single(result.Value!);
            Assert.Equal(-2.5m, response.Quantity);
            Assert.Equal(1, store.Writes);
        }

        [Fact]
        public async Task ARetryAfterTheMovementWasPersistedReturnsTheStoredMovement()
        {
            var store = new FakeStore { LoseResponseAfterWrite = true };
            var handler = CreateHandler(store);

            await Assert.ThrowsAsync<TimeoutException>(() => handler.Handle(Command(), default));
            var retry = await handler.Handle(Command(), default);

            Assert.True(retry.IsSuccess, retry.Error?.Code);
            Assert.Single(retry.Value!);
            Assert.Equal(1, store.Writes);
        }

        [Fact]
        public async Task AReplayWithAConflictingQuantityIsRefusedWithoutASecondWrite()
        {
            var store = new FakeStore();
            var handler = CreateHandler(store);

            await handler.Handle(Command(), default);
            var replay = await handler.Handle(Command(quantity: 5m), default);

            Assert.True(replay.IsFailure);
            Assert.Equal(IdempotencyErrors.KeyReusedCode, replay.Error!.Code);
            Assert.Equal(1, store.Writes);
        }

        private static RecordStockMovementCommandHandler CreateHandler(FakeStore store) =>
            new(
                store,
                new FakeAlertEvaluator(),
                new FakeTenantUser(),
                new StubTenantContextAccessor(TenantContext.Create(TenantId, "fixture", true)));

        private static RecordStockMovementCommand Command(decimal quantity = 2.5m) => new()
        {
            BranchId = BranchId,
            ItemId = ItemId,
            Type = StockMovementType.Consume,
            Quantity = quantity,
            Reason = "spillage",
            IdempotencyKey = Key,
        };

        private sealed class FakeTenantUser : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

            public Guid? TenantId => StockMovementReplayTests.TenantId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => null;

            public TenantAccountAccess? AccountAccess { get; } = new(false, "1", true);
        }

        private sealed class FakeAlertEvaluator : IInventoryAlertEvaluator
        {
            public Task<Result> EvaluateStockAsync(
                Guid branchId, Guid itemId, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());

            public Task<Result> EvaluateExpiryAsync(
                Guid? branchId, Guid? itemId, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());
        }

        private sealed class FakeStore : IStockMovementStore
        {
            private readonly Dictionary<string, List<StockMovement>> byKey = new(StringComparer.Ordinal);

            public bool LoseResponseAfterWrite { get; init; }

            private bool lost;

            public int Writes { get; private set; }

            public Task<Result<IReadOnlyList<StockMovementResponse>>> RecordAsync(
                Guid branchId,
                Guid itemId,
                Guid? batchId,
                StockMovementType type,
                decimal quantity,
                string reason,
                string idempotencyKey,
                Guid actorUserId,
                CancellationToken cancellationToken)
            {
                if (byKey.TryGetValue(idempotencyKey, out var existing))
                {
                    return Task.FromResult(
                        StockMovementReplay.Matches(existing, itemId, type, reason, quantity, batchId)
                            ? Result.Success(ToResponses(existing))
                            : Result.Failure<IReadOnlyList<StockMovementResponse>>(
                                IdempotencyErrors.KeyReused()));
                }

                var movement = StockMovement.Create(
                    Guid.CreateVersion7(),
                    itemId,
                    branchId,
                    batchId ?? Guid.CreateVersion7(),
                    type,
                    type == StockMovementType.Adjust ? quantity : -quantity,
                    reason,
                    idempotencyKey,
                    Now,
                    actorUserId);
                byKey[idempotencyKey] = [movement];
                Writes++;
                if (LoseResponseAfterWrite && !lost)
                {
                    lost = true;
                    throw new TimeoutException("The committed response was lost.");
                }

                return Task.FromResult(Result.Success(ToResponses([movement])));
            }

            public Task<StockMovementListPage> ListAsync(
                StockMovementListRequest request, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The recording flow never lists movements.");

            public void Seed(RecordStockMovementCommand command)
            {
                var movement = StockMovement.Create(
                    Guid.CreateVersion7(),
                    command.ItemId,
                    command.BranchId,
                    Guid.CreateVersion7(),
                    command.Type,
                    -command.Quantity,
                    command.Reason!,
                    command.IdempotencyKey!,
                    Now,
                    Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"));
                byKey[command.IdempotencyKey!] = [movement];
                Writes++;
            }

            private static IReadOnlyList<StockMovementResponse> ToResponses(
                IReadOnlyList<StockMovement> movements) =>
                movements
                    .Select(movement => new StockMovementResponse(
                        movement.Id,
                        movement.ItemId,
                        movement.BranchId,
                        movement.BatchId,
                        movement.Type.ToString(),
                        movement.Quantity,
                        movement.Reason,
                        movement.CreatedAt,
                        movement.CreatedBy))
                    .ToArray();
        }
    }
}
