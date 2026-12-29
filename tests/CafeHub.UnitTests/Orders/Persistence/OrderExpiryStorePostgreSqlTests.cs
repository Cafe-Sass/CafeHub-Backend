using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Orders;
using CafeHub.Infrastructure.Persistence.Tenant;
using CafeHub.UnitTests.Menu.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.UnitTests.Orders.Persistence
{
    public sealed class OrderExpiryStorePostgreSqlTests
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

        [Task47PostgreSqlFact]
        public async Task AnAmbientTransactionIsReusedAndNeverCommittedByTheStore()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var order = await SeedStaleOrderAsync(context);

            await using var ambient = await context.Database.BeginTransactionAsync();
            context.ChangeTracker.Clear();

            var expired = await new OrderExpiryStore(context)
                .ExpireStaleOrdersAsync(null, order.Id, Now.AddMinutes(10), CancellationToken.None);

            Assert.Equal(order.Id, Assert.Single(expired).OrderId);
            Assert.NotNull(context.Database.CurrentTransaction);
            await AssertStoredStateAsync(context, order.Id, expired: true);

            await ambient.RollbackAsync();
            context.ChangeTracker.Clear();

            await using var fresh = database.CreateContext();
            await AssertStoredStateAsync(fresh, order.Id, expired: false);
        }

        [Task47PostgreSqlFact]
        public async Task WithoutAnAmbientTransactionTheStoreOwnsAndCommitsItsTransaction()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var order = await SeedStaleOrderAsync(context);

            var expired = await new OrderExpiryStore(context)
                .ExpireStaleOrdersAsync(null, order.Id, Now.AddMinutes(10), CancellationToken.None);

            Assert.Equal(order.Id, Assert.Single(expired).OrderId);
            await using var fresh = database.CreateContext();
            await AssertStoredStateAsync(fresh, order.Id, expired: true);
        }

        [Task47PostgreSqlFact]
        public async Task RepeatedExpiryIsIdempotentAndKeepsOneMissRow()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var order = await SeedStaleOrderAsync(context);
            var store = new OrderExpiryStore(context);

            var first = await store.ExpireStaleOrdersAsync(null, order.Id, Now.AddMinutes(10), CancellationToken.None);
            var second = await store.ExpireStaleOrdersAsync(null, order.Id, Now.AddMinutes(20), CancellationToken.None);

            Assert.Equal(order.Id, Assert.Single(first).OrderId);
            Assert.Empty(second);
            await using var fresh = database.CreateContext();
            Assert.Equal(1, await fresh.OrderResponseMisses.CountAsync(miss => miss.OrderId == order.Id));
        }

        [Task47PostgreSqlFact]
        public async Task AnExpiryWithoutStaleOrdersWritesNothing()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var order = await SeedStaleOrderAsync(context);

            var expired = await new OrderExpiryStore(context)
                .ExpireStaleOrdersAsync(null, order.Id, Now, CancellationToken.None);

            Assert.Empty(expired);
            await using var fresh = database.CreateContext();
            Assert.False(await fresh.OrderResponseMisses.AnyAsync(miss => miss.OrderId == order.Id));
        }

        [Task47PostgreSqlFact]
        public async Task ABranchExpiryExpiresEveryStaleOrderInTheBranch()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var first = await SeedStaleOrderAsync(context, orderNumber: 1);
            var second = await SeedStaleOrderAsync(context, orderNumber: 2, branchId: first.BranchId);

            var expired = await new OrderExpiryStore(context)
                .ExpireStaleOrdersAsync(first.BranchId, null, Now.AddMinutes(10), CancellationToken.None);

            Assert.Equal(
                new[] { first.Id, second.Id }.OrderBy(id => id),
                expired.Select(item => item.OrderId).OrderBy(id => id));
            await using var fresh = database.CreateContext();
            Assert.Equal(2, await fresh.OrderResponseMisses.CountAsync(
                miss => miss.BranchId == first.BranchId));
        }

        [Task47PostgreSqlFact]
        public async Task ACancelledExpiryDoesNotCommitCallerOwnedChanges()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();
            var order = await SeedStaleOrderAsync(context);

            await using var ambient = await context.Database.BeginTransactionAsync();
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new OrderExpiryStore(context)
                    .ExpireStaleOrdersAsync(null, order.Id, Now.AddMinutes(10), cancellation.Token));

            Assert.NotNull(context.Database.CurrentTransaction);
            await ambient.RollbackAsync();
            context.ChangeTracker.Clear();

            await using var fresh = database.CreateContext();
            await AssertStoredStateAsync(fresh, order.Id, expired: false);
        }

        private static async Task<Order> SeedStaleOrderAsync(
            TenantDbContext context,
            int orderNumber = 1,
            Guid? branchId = null)
        {
            var branch = await context.Branches.FirstOrDefaultAsync(
                item => branchId == null || item.Id == branchId);
            if (branch is null)
            {
                branch = Branch.Create(Guid.CreateVersion7(), "North", BranchLifecycleStatus.Active, null, null, null, Now);
                context.Branches.Add(branch);
            }

            var package = await context.WifiPackages.FirstOrDefaultAsync();
            if (package is null)
            {
                package = WifiPackage.Create(
                    Guid.CreateVersion7(), "Thirty Minutes", 30, null, WifiDataMode.Unlimited, null, 15m, 1, Now, null);
                context.WifiPackages.Add(package);
            }

            var item = OrderItem.CreateWifiLine(
                Guid.CreateVersion7(), 1, package.Id, package.Name, package.DurationMinutes, package.SpeedMbps, package.Price, 1, Now, null);
            var order = Order.Create(
                Guid.CreateVersion7(),
                branch.Id,
                null,
                orderNumber,
                DateOnly.FromDateTime(Now.UtcDateTime),
                OrderServiceType.WifiOnly,
                OrderSource.Guest,
                "Guest Amber Acorn",
                null,
                null,
                NewPublicReference(),
                $"expiry-test-{Guid.NewGuid():N}",
                null,
                Now,
                Now.AddMinutes(5),
                [item],
                null);

            context.Orders.Add(order);
            await context.SaveChangesAsync();
            return order;
        }

        private static async Task AssertStoredStateAsync(
            TenantDbContext context,
            Guid orderId,
            bool expired)
        {
            var status = await context.Orders.AsNoTracking()
                .Where(order => order.Id == orderId)
                .Select(order => order.Status)
                .SingleAsync();
            var misses = await context.OrderResponseMisses.AsNoTracking()
                .CountAsync(miss => miss.OrderId == orderId);

            Assert.Equal(expired ? OrderStatus.Expired : OrderStatus.Pending, status);
            Assert.Equal(expired ? 1 : 0, misses);
        }

        private static string NewPublicReference() => Guid.NewGuid().ToString("N")[..22];
    }
}
