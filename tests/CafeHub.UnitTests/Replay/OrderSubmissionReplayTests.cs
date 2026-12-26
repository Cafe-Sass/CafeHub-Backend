using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Billing.Contracts;
using CafeHub.Application.Idempotency;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.Tables.DTOs;
using CafeHub.Application.Tables.Queries;
using CafeHub.Application.Wifi.Contracts;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Metrics;
using MediatR;

namespace CafeHub.UnitTests.Replay
{
    public sealed class OrderSubmissionReplayTests
    {
        private const string Code = "Abcdefghijklmnopqrstuv";
        private const string Key = "idempotency-key-1234";

        private static readonly Guid BranchId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        private static readonly Guid TableId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid SizeId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid AddonId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T10:00:00Z");

        [Fact]
        public async Task ARepeatedSubmissionWithTheSameKeyPersistsOneOrder()
        {
            var store = new FakeOrderStore();
            var handler = CreateHandler(store);

            var first = await handler.Handle(Valid(), default);
            var second = await handler.Handle(Valid(), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.True(second.IsSuccess, second.Error?.Code);
            Assert.Equal(first.Value, second.Value);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(1, store.CommittedOrders);
        }

        [Fact]
        public async Task AConcurrentDuplicateInsertLeavesTheWinnersSingleOrder()
        {
            var store = new FakeOrderStore { ConcurrentWinnerCommits = true };
            var handler = CreateHandler(store);

            var result = await handler.Handle(Valid(), default);

            Assert.True(result.IsFailure);
            Assert.Equal(IdempotencyErrors.KeyReusedCode, result.Error!.Code);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(1, store.CommittedOrders);
        }

        [Fact]
        public async Task AConcurrentSameBodyReplayReturnsTheStoredOrder()
        {
            var stored = new SubmitOrderResult(
                7, "reference0000000000007", "Pending", 22m, Now.AddSeconds(300));
            var store = new FakeOrderStore { ReplayOnAdd = stored };
            var handler = CreateHandler(store);

            var result = await handler.Handle(Valid(), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(stored, result.Value);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(0, store.CommittedOrders);
        }

        [Fact]
        public async Task ARetryAfterTheCommittedResponseWasLostReplaysTheStoredOrder()
        {
            var store = new FakeOrderStore { LoseResponseAfterCommit = true };
            var handler = CreateHandler(store);

            await Assert.ThrowsAsync<TimeoutException>(() => handler.Handle(Valid(), default));
            var retry = await handler.Handle(Valid(), default);

            Assert.True(retry.IsSuccess, retry.Error?.Code);
            Assert.Equal(1, store.AddCalls);
            Assert.Equal(1, store.CommittedOrders);
        }

        private static SubmitOrderCommandHandler CreateHandler(FakeOrderStore store) =>
            new(
                new FakeSender(),
                store,
                new FakeAllocator(),
                new FakeReferenceGenerator(),
                new FakeBillStore(),
                new FakeWifiPackageStore(),
                new FakeWifiSettingsStore(),
                new FakeWifiVoucherStore(),
                new OrdersOptions(),
                new FixedClock(),
                new FakeAuditWriter(),
                new ApplicationMetrics());

        private static SubmitOrderCommand Valid() => new()
        {
            IdempotencyKey = Key,
            Code = Code,
            ServiceType = OrderServiceType.DineIn,
            GuestDisplayName = "Sara",
            GuestDeviceId = "device-1234567890_ab",
            ExpectedTotal = 22m,
            Lines = [new SubmitOrderLine(ProductId, SizeId, [AddonId], 2, 10m, [2m])],
        };

        private static GuestQrContext Qr() => new(
            "Cafe", BranchId, "Downtown", TableId, 5,
            new CafeHub.Application.CafeProfile.DTOs.GuestBranding(
                "Cafe", null, null, null, null, null, null, null));

        private static OrderCatalog Catalog() => new(
            [
                new OrderCatalogProduct(
                    ProductId,
                    "Latte",
                    Guid.Parse("44444444-4444-4444-4444-444444444444"),
                    ProductStatus.Active,
                    true,
                    true,
                    [new OrderCatalogSize(SizeId, "Large", 10m)],
                    [new OrderCatalogAddon(AddonId, "Oat milk", 2m)]),
            ]);

        private sealed class FixedClock : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeSender : ISender
        {
            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default)
            {
                if (request is ResolveGuestQrQuery && typeof(TResponse) == typeof(Result<GuestQrContext>))
                {
                    return Task.FromResult((TResponse)(object)Result.Success(Qr()));
                }

                throw new NotSupportedException("Only the guest QR query is handled.");
            }

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest =>
                throw new NotSupportedException("The handler only sends a request with a response.");

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The handler only sends a typed request.");

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The handler does not stream requests.");

            public IAsyncEnumerable<object?> CreateStream(
                object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The handler does not stream requests.");
        }

        private sealed class FakeAllocator : IOrderNumberAllocator
        {
            public Task<OrderNumberAllocation> AllocateAsync(
                Guid branchId, CancellationToken cancellationToken) =>
                Task.FromResult(new OrderNumberAllocation(1, new DateOnly(2026, 11, 29)));
        }

        private sealed class FakeReferenceGenerator : IOrderPublicReferenceGenerator
        {
            private int calls;

            public string Generate() => $"reference{(++calls).ToString().PadLeft(13, '0')}";
        }

        private sealed class FakeAuditWriter : ITenantAuditWriter
        {
            public Task<Result> WriteAsync(TenantAuditEntry entry, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());
        }

        private sealed class FakeBillStore : IBillStore
        {
            public Task<Result<Bill>> ResolveOpenBillAsync(
                Guid branchId,
                Guid? tableId,
                DateTimeOffset now,
                Guid? actorId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("A guest submission never resolves a bill.");

            public Task<BillSettlement?> FindForCloseAsync(
                Guid? branchId,
                Guid billId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("A guest submission never closes a bill.");

            public Task<Result> SaveCloseAsync(
                Bill bill,
                decimal remainingAmount,
                Guid actorId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("A guest submission never closes a bill.");
        }

        private sealed class FakeWifiPackageStore : IWifiPackageStore
        {
            public Task<WifiPackageListPage> ListAsync(
                WifiPackageListRequest request, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never lists packages.");

            public Task<WifiPackageResponse?> GetAsync(
                Guid packageId, CancellationToken cancellationToken) =>
                Task.FromResult<WifiPackageResponse?>(null);

            public Task<bool> ActiveNameExistsAsync(
                string name, Guid? excludePackageId, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never checks package names.");

            public Task<Result<WifiPackageResponse>> CreateAsync(
                WifiPackage package, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never creates packages.");

            public Task<Result<WifiPackageResponse>> UpdateAsync(
                Guid packageId,
                string concurrencyToken,
                string name,
                int durationMinutes,
                decimal? speedMbps,
                WifiDataMode dataMode,
                int? quotaMb,
                decimal price,
                int sortOrder,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never updates packages.");

            public Task<Result<WifiPackageResponse>> ChangeStatusAsync(
                Guid packageId,
                WifiPackageStatus status,
                string concurrencyToken,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never changes package status.");
        }

        private sealed class FakeWifiSettingsStore : IWifiSettingsStore
        {
            public Task<WifiSettingsResponse> GetAsync(
                Guid? branchId, CancellationToken cancellationToken) =>
                Task.FromResult(new WifiSettingsResponse(WifiPolicy.Free, "1", []));

            public Task<Result<WifiSettingsResponse>> UpdatePolicyAsync(
                WifiPolicy policy,
                string concurrencyToken,
                Guid actorUserId,
                Guid? branchId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never updates the policy.");

            public Task<Result<WifiNetworkResponse?>> SetNetworkAsync(
                Guid? branchIdScope,
                Guid branchId,
                string? ssid,
                WifiSecurity? security,
                string? password,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never updates a network.");
        }

        private sealed class FakeWifiVoucherStore : IWifiVoucherStore
        {
            public Task<Result> IssueForOrderAsync(
                Order order, Guid? actorUserId, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());

            public Task<bool> HasAvailableAsync(
                Guid packageId, CancellationToken cancellationToken) =>
                Task.FromResult(false);

            public Task<IReadOnlySet<string>> FindExistingCodesAsync(
                Guid packageId,
                IReadOnlyCollection<string> codes,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never imports vouchers.");

            public Task<Result> InsertImportedAsync(
                Guid packageId,
                IReadOnlyList<WifiVoucher> vouchers,
                WifiVoucherImportResult counts,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never imports vouchers.");

            public Task<WifiVoucherSummary> GetSummaryAsync(
                Guid packageId, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never reads voucher counts.");

            public Task<Result> VoidAsync(
                Guid packageId, string code, Guid actorUserId, CancellationToken cancellationToken) =>
                throw new NotSupportedException("The submission never voids vouchers.");
        }

        private sealed class FakeOrderStore : IOrderStore
        {
            private readonly Dictionary<string, StoredOrder> stored = new(StringComparer.Ordinal);

            public bool ConcurrentWinnerCommits { get; init; }

            public bool LoseResponseAfterCommit { get; init; }

            public SubmitOrderResult? ReplayOnAdd { get; init; }

            public int AddCalls { get; private set; }

            public int CommittedOrders { get; private set; }

            public Task<OrderCatalog> LoadCatalogAsync(
                Guid branchId,
                IReadOnlyCollection<Guid> productIds,
                CancellationToken cancellationToken) =>
                Task.FromResult(Catalog());

            public Task<Result<OrderInsertResult>> AddAsync(
                Order order, CancellationToken cancellationToken)
            {
                AddCalls++;
                if (ReplayOnAdd is { } replay)
                {
                    return Task.FromResult(Result.Success(
                        new OrderInsertResult(replay, AlreadyExisted: true)));
                }

                var result = new SubmitOrderResult(
                    order.OrderNumber,
                    order.PublicReference,
                    order.Status.ToString(),
                    order.TotalAmount,
                    order.ResponseDeadline);

                if (ConcurrentWinnerCommits)
                {
                    stored[order.IdempotencyKey] = new StoredOrder(order.RequestHash!, result);
                    CommittedOrders++;
                    return Task.FromResult(Result.Failure<OrderInsertResult>(IdempotencyErrors.KeyReused()));
                }

                stored[order.IdempotencyKey] = new StoredOrder(order.RequestHash!, result);
                CommittedOrders++;
                if (LoseResponseAfterCommit)
                {
                    throw new TimeoutException("The committed response was lost.");
                }

                return Task.FromResult(Result.Success(
                    new OrderInsertResult(result, AlreadyExisted: false)));
            }

            public Task<StoredOrder?> FindByIdempotencyKeyAsync(
                Guid branchId, string idempotencyKey, CancellationToken cancellationToken) =>
                Task.FromResult(stored.GetValueOrDefault(idempotencyKey));
        }
    }
}
