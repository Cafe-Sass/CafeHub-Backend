using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Orders.Commands;
using CafeHub.Application.Seeding;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedOperationalHistoryTests
    {
        [Fact]
        public async Task TheHistoryStep_CreatesEveryOrderStatusAndReconcilesClosedBills()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);

            var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedStepStatus.Created, result.Value.Status);
            Assert.Contains(nameof(OrderStatus.Accepted), fake.OrderStatuses);
            Assert.Contains(nameof(OrderStatus.Rejected), fake.OrderStatuses);
            Assert.Contains(nameof(OrderStatus.Expired), fake.OrderStatuses);

            var closed = fake.AllBills
                .Where(bill => bill.Status == nameof(BillStatus.Closed))
                .ToArray();
            Assert.NotEmpty(closed);
            Assert.All(closed, bill => Assert.Equal(bill.Total, bill.Paid));
            Assert.Equal(closed.Length, fake.ReceiptsCreated);
            Assert.DoesNotContain(
                fake.AllBills,
                bill => bill.TableNumber is null && bill.Status == nameof(BillStatus.Open));

            Assert.All(state.Cafes, cafe =>
            {
                Assert.NotEmpty(cafe.History.ConfirmedPayments);
                Assert.False(string.IsNullOrWhiteSpace(cafe.History.GuestOrderReference));
                Assert.False(string.IsNullOrWhiteSpace(cafe.History.GuestBillReference));
            });

            Assert.NotEmpty(fake.PaymentQueries);
            Assert.All(fake.PaymentQueries, query => Assert.NotNull(query.BranchId));

            Assert.NotEmpty(fake.CloseBillCommands);
            Assert.All(
                fake.CloseBillCommands,
                command => Assert.True(Bill.IsValidCloseReason(command.Reason)));
        }

        [Fact]
        public void TheSeedUsesASupportedPrintFailureCode()
        {
            Assert.True(PrintFailureCodes.IsSupported(SeedOperationsHistoryStep.DemoPrintFailureCode));
        }

        [Theory]
        [InlineData("Open", "InReview", true)]
        [InlineData("Open", "Open", false)]
        [InlineData("Approved", "InReview", false)]
        [InlineData("Rejected", "Rejected", false)]
        public void ARerunOnlyAdvancesRefundsThatAreStillOpen(
            string currentStatus,
            string target,
            bool expected)
        {
            Assert.Equal(expected, SeedOperationsHistoryStep.ShouldAdvanceRefund(currentStatus, target));
        }

        [Fact]
        public async Task TheDemoMuteTargetsTheMostRecentRejectedOrder()
        {
            var clock = new SeedClock();
            var state = new SeedRunState();
            var nagma = state.GetOrAddCafe(SeedDemoData.NagmaSlug, SeedDemoData.NagmaName);
            var older = Guid.NewGuid();
            var newer = Guid.NewGuid();
            nagma.History.RejectedOrders.Add(new SeedHistoryOrderRef(older, clock.GetUtcNow().AddDays(-14)));
            nagma.History.RejectedOrders.Add(new SeedHistoryOrderRef(newer, clock.GetUtcNow()));
            var fake = new FakeHistorySender(clock);
            var step = new SeedOperationsHistoryStep(state, clock);

            var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal([newer], fake.MutedOrderIds);
        }

        [Fact]
        public async Task ASecondHistoryRun_CreatesNothingAndKeepsTheSameCounts()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);
            var sessions = new FakeHistorySessionFactory(fake);

            var first = await ExecuteAsync(step, sessions);
            Assert.True(first.IsSuccess, first.Error?.Message);
            var counts = (fake.OrdersCreated, fake.BillsCreated, fake.PaymentsCreated, fake.ReceiptsCreated);

            var second = await ExecuteAsync(step, sessions);

            Assert.True(second.IsSuccess, second.Error?.Message);
            Assert.Equal(SeedStepStatus.Exists, second.Value.Status);
            Assert.Equal(
                counts,
                (fake.OrdersCreated, fake.BillsCreated, fake.PaymentsCreated, fake.ReceiptsCreated));
        }

        [Fact]
        public async Task AnOpenBillFromAnEarlierDayIsSettledOnTheCurrentDay()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);
            var openedAt = new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
            var seededId = fake.SeedOpenBill(SeedDemoData.NagmaSlug, 1, openedAt);

            using (clock.BeginScope(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)))
            {
                var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));
                Assert.True(result.IsSuccess, result.Error?.Message);
            }

            var bill = fake.AllBills.Single(item => item.Id == seededId);
            Assert.Equal(nameof(BillStatus.Closed), bill.Status);
            Assert.Equal(new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero), bill.ClosedAt);
        }

        [Fact]
        public async Task ALaterCalendarDayCreatesANewOrderHistoryWindow()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);

            using (clock.BeginScope(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)))
            {
                var first = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));
                Assert.True(first.IsSuccess, first.Error?.Message);
            }

            var firstCount = fake.OrdersCreated;
            Assert.True(firstCount > 0);

            using (clock.BeginScope(new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero)))
            {
                var second = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));
                Assert.True(second.IsSuccess, second.Error?.Message);
            }

            // The next calendar day adds one new day of orders for each demo cafe; older days stay deduplicated.
            Assert.Equal(firstCount + (15 * SeedDemoData.Cafes.Count), fake.OrdersCreated);
        }

        [Fact]
        public async Task GeneratedGuestNames_AreDigitFreeValidAndUniquePerCafeAcrossAllOrderPaths()
        {
            var names = await CaptureGuestNamesAsync();

            Assert.NotEmpty(names);
            Assert.Contains(names, entry => entry.Kind == "normal");
            Assert.Contains(names, entry => entry.Kind == "assisted");
            Assert.Contains(names, entry => entry.Kind == "wifi");

            Assert.All(names, entry =>
            {
                Assert.DoesNotContain(entry.DisplayName, char.IsDigit);
                Assert.True(Order.IsValidGuestDisplayName(entry.DisplayName), entry.DisplayName);
            });

            foreach (var cafe in names.GroupBy(entry => entry.CafeSlug))
            {
                Assert.Equal(14 * 15, cafe.Count());
                Assert.Equal(cafe.Count(), cafe.Select(entry => entry.DisplayName).Distinct().Count());
            }
        }

        [Fact]
        public async Task GeneratedGuestNames_AreDeterministicAcrossRuns()
        {
            var first = await CaptureGuestNamesAsync();
            var second = await CaptureGuestNamesAsync();

            Assert.Equal(first, second);
        }

        [Fact]
        public async Task ExpiredOrders_AreSentAsOrderScopedCommands()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);

            var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.NotEmpty(fake.ExpiryScopes);
            Assert.All(fake.ExpiryScopes, scope =>
            {
                Assert.Null(scope.BranchId);
                Assert.NotNull(scope.OrderId);
            });

            var validator = new ExpireStaleOrdersCommandValidator();
            Assert.All(fake.ExpiryScopes, scope =>
                Assert.True(validator.Validate(
                    new ExpireStaleOrdersCommand(scope.BranchId, scope.OrderId)).IsValid));

            Assert.Equal(
                fake.ExpiryScopes.Count,
                fake.ExpiryScopes.Select(scope => scope.OrderId).Distinct().Count());
            Assert.Equal(
                fake.OrderStatuses.Count(status => status == nameof(OrderStatus.Expired)),
                fake.ExpiryScopes.Count);
        }

        [Fact]
        public async Task AnUnreachableOperationsState_IsReportedAsSkippedWithItsReason()
        {
            var clock = new SeedClock();
            var state = new SeedRunState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOperationsHistoryStep(state, clock);

            var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedStepStatus.Skipped, result.Value.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Value.Reason));
            Assert.Contains("print connector", result.Value.Reason, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("barista", result.Value.Reason, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<List<(string CafeSlug, string Kind, string DisplayName)>>
            CaptureGuestNamesAsync()
        {
            var clock = new SeedClock();
            var state = CreateState();
            var fake = new FakeHistorySender(clock);
            var step = new SeedOrdersHistoryStep(state, clock);

            var result = await ExecuteAsync(step, new FakeHistorySessionFactory(fake));

            Assert.True(result.IsSuccess, result.Error?.Message);
            return fake.GuestNames;
        }

        private static async Task<Result<SeedStepOutcome>> ExecuteAsync(
            ISeedCafeStep step,
            ISeedCafeSessionFactory sessions)
        {
            var result = Result.Success(SeedStepOutcome.Exists());

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var opened = await sessions.OpenAsync(cafe.Slug, cafe.OwnerEmail, CancellationToken.None);
                if (opened.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(opened.Error!);
                }

                await using var session = opened.Value;
                result = await step.ExecuteAsync(session, cafe, CancellationToken.None);
                if (result.IsFailure)
                {
                    return result;
                }
            }

            return result;
        }

        private static SeedRunState CreateState()
        {
            var state = new SeedRunState();

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var cafeState = state.GetOrAddCafe(cafe.Slug, cafe.Name);
                foreach (var name in new[] { "Latte", "Iced Latte", "Club Sandwich", "Cheesecake" })
                {
                    cafeState.Products.Add(new SeedProductState(
                        Guid.NewGuid(),
                        name,
                        Guid.NewGuid(),
                        70m,
                        name == "Club Sandwich" ? "Kitchen" : "Bar"));
                }
            }

            return state;
        }
    }
}
