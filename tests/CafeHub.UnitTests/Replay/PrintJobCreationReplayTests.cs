using CafeHub.Application.Printing;
using CafeHub.Application.Printing.Contracts;
using CafeHub.Domain.Tenants;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Replay
{
    public sealed class PrintJobCreationReplayTests
    {
        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid StationId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid PrinterId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T12:00:00Z");

        [Fact]
        public async Task ARepeatedEnqueueCreatesOneJob()
        {
            var order = PendingOrder();
            var store = new FakePrintJobStore();

            var creator = Creator(store);
            await creator.EnqueueOrderTicketAsync(order, default);
            await creator.EnqueueOrderTicketAsync(order, default);

            var job = Assert.Single(store.Added);
            Assert.Equal(PrinterId, job.PrinterId);
            Assert.Equal(
                PrintJob.BuildDedupeKey(PrintDocumentType.OrderTicket, order.Id, PrinterId),
                job.DedupeKey);
        }

        [Fact]
        public async Task AConcurrentDuplicateProducesTheSameDedupeKey()
        {
            var order = PendingOrder();
            var first = new FakePrintJobStore();
            var second = new FakePrintJobStore();

            await Creator(first).EnqueueOrderTicketAsync(order, default);
            await Creator(second).EnqueueOrderTicketAsync(order, default);

            Assert.Equal(
                Assert.Single(first.Added).DedupeKey,
                Assert.Single(second.Added).DedupeKey);
        }

        [Fact]
        public async Task ARetryAfterAFailedEnqueueCreatesOneJob()
        {
            var order = PendingOrder();
            var store = new FakePrintJobStore { FailLookupOnce = true };
            var creator = Creator(store);

            await creator.EnqueueOrderTicketAsync(order, default);
            Assert.Empty(store.Added);

            await creator.EnqueueOrderTicketAsync(order, default);

            Assert.Single(store.Added);
        }

        private static PrintJobCreator Creator(FakePrintJobStore store) =>
            new(store, new FixedClock(), NullLogger<PrintJobCreator>.Instance);

        private static Order PendingOrder() =>
            Order.Create(
                Guid.CreateVersion7(),
                BranchId,
                Guid.Parse("55555555-5555-5555-5555-555555555555"),
                7,
                new DateOnly(2026, 11, 29),
                OrderServiceType.DineIn,
                OrderSource.Guest,
                "Sara",
                "device-identifier-0001",
                null,
                "Abcdefghijklmnopqrstuv",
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
                        StationId,
                        "Latte",
                        "Regular",
                        4.50m,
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

        private sealed class FakePrintJobStore : IPrintJobStore
        {
            private readonly HashSet<string> committed = new(StringComparer.Ordinal);

            public bool FailLookupOnce { get; init; }

            private bool failed;

            public List<PrintJob> Added { get; } = [];

            public Task<IReadOnlyList<PrintRouteTarget>> FindStationRoutesAsync(
                Guid branchId,
                PrintDocumentType documentType,
                IReadOnlyCollection<Guid> stationIds,
                CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<PrintRouteTarget>>(
                    stationIds.Contains(StationId)
                        ? [new PrintRouteTarget(PrinterId, StationId, 48)]
                        : []);

            public Task<PrintRouteTarget?> FindBranchRouteAsync(
                Guid branchId,
                PrintDocumentType documentType,
                CancellationToken cancellationToken) =>
                Task.FromResult<PrintRouteTarget?>(null);

            public Task<IReadOnlySet<string>> FindExistingDedupeKeysAsync(
                Guid branchId,
                IReadOnlyCollection<string> dedupeKeys,
                CancellationToken cancellationToken)
            {
                if (FailLookupOnce && !failed)
                {
                    failed = true;
                    throw new TimeoutException("The dedupe lookup failed.");
                }

                return Task.FromResult<IReadOnlySet<string>>(
                    new HashSet<string>(committed, StringComparer.Ordinal));
            }

            public void Add(PrintJob job)
            {
                Added.Add(job);
                committed.Add(job.DedupeKey);
            }
        }
    }
}
