using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Billing;
using CafeHub.UnitTests.Menu.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.UnitTests.Billing.Persistence
{
    public sealed class PaymentStorePostgreSqlTests
    {
        [Task47PostgreSqlFact]
        public async Task ASettlementLoadsOrderItemsForReceiptComposition()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();

            var now = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
            var branch = Branch.Create(Guid.CreateVersion7(), "North", BranchLifecycleStatus.Active, null, null, null, now);
            var package = WifiPackage.Create(
                Guid.CreateVersion7(), "Thirty Minutes", 30, null, WifiDataMode.Unlimited, null, 15m, 1, now, null);
            var bill = Bill.Create(
                Guid.CreateVersion7(), branch.Id, null, NewPublicReference(), now, null);
            var item = OrderItem.CreateWifiLine(
                Guid.CreateVersion7(), 1, package.Id, package.Name, package.DurationMinutes, package.SpeedMbps, package.Price, 1, now, null);
            var order = Order.Create(
                Guid.CreateVersion7(),
                branch.Id,
                null,
                1,
                DateOnly.FromDateTime(now.UtcDateTime),
                OrderServiceType.WifiOnly,
                OrderSource.Guest,
                "Guest Amber Acorn",
                null,
                null,
                NewPublicReference(),
                "payment-store-test",
                null,
                now,
                now.AddMinutes(5),
                [item],
                null);
            order.AcceptAutomatically(now);
            order.AttachToBill(bill.Id);
            context.AddRange(branch, package, bill, order);
            await context.SaveChangesAsync();

            await using var transaction = await context.Database.BeginTransactionAsync();
            var store = new PaymentStore(context, new NoopAuditWriter());
            var settlement = await store.FindSettlementAsync(null, bill.Id, CancellationToken.None);
            var proofSettlement = await store.FindForProofAsync(bill.PublicReference, CancellationToken.None);

            Assert.NotNull(settlement);
            Assert.NotNull(proofSettlement);
            var loaded = Assert.Single(settlement!.AcceptedOrders);
            var loadedItem = Assert.Single(loaded.Items);
            Assert.Equal(package.Name, loadedItem.ProductName);
            Assert.Equal(1, loadedItem.Quantity);
            Assert.Single(Assert.Single(proofSettlement!.AcceptedOrders).Items);
            await transaction.RollbackAsync();
        }

        private static string NewPublicReference() => Guid.NewGuid().ToString("N")[..22];

        private sealed class NoopAuditWriter : ITenantAuditWriter
        {
            public Task<Result> WriteAsync(TenantAuditEntry entry, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success());
        }
    }
}
