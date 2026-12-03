using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Menu.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CafeHub.UnitTests.Billing.Persistence
{
    public sealed class BillClosePostgreSqlTests
    {
        [Task47PostgreSqlFact]
        public async Task AnAutomaticallyClosedBillSatisfiesTheClosePairAndTheDatabaseRefusesAHalfClosedBill()
        {
            await using var database = await Task47PostgreSqlDatabase.CreateAsync();
            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();

            var now = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
            var branch = Branch.Create(
                Guid.CreateVersion7(), "North", BranchLifecycleStatus.Active, null, null, null, now);
            var actor = TenantUser.Create(
                Guid.CreateVersion7(),
                TenantUserKind.Owner,
                "demo-owner",
                "DEMO-OWNER",
                "Demo Owner",
                "owner@example.test",
                "OWNER@EXAMPLE.TEST",
                null,
                "password-hash",
                "security-stamp",
                "concurrency-stamp",
                now);
            var bill = Bill.Create(
                Guid.CreateVersion7(), branch.Id, null, NewPublicReference(), now, actor.Id);
            bill.Close(Bill.AutomaticCloseReason, actor.Id, now);

            context.AddRange(branch, actor, bill);
            await context.SaveChangesAsync();

            var stored = await context.Bills.AsNoTracking().SingleAsync(item => item.Id == bill.Id);
            Assert.Equal(BillStatus.Closed, stored.Status);
            Assert.Equal(Bill.AutomaticCloseReason, stored.CloseReason);
            Assert.NotNull(stored.ClosedAt);
            Assert.Equal(actor.Id, stored.ClosedByUserId);

            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                context.Database.ExecuteSqlRawAsync(
                    "UPDATE bills SET close_reason = NULL WHERE id = {0}", bill.Id));
            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
            Assert.Equal("ck_bills_close_pair", exception.ConstraintName);
        }

        private static string NewPublicReference() => Guid.NewGuid().ToString("N")[..22];
    }
}
