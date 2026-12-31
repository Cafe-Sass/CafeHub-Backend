using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Dashboard;
using CafeHub.Application.Pagination;
using CafeHub.UnitTests.TestSupport;
using FluentValidation.TestHelper;

namespace CafeHub.UnitTests.Ai
{
    public sealed class AiOperationsQueryTests
    {
        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly PaginationOptions Options = new() { DefaultPageSize = 20, MaxPageSize = 100 };

        [Fact]
        public void OperationValidatorsRequireDatesAndEnforceThePagingBounds()
        {
            var stock = new GetAiInventoryStockQueryValidator(Options);
            stock.TestValidate(new GetAiInventoryStockQuery { BranchId = BranchId, Page = 1, PageSize = 100 })
                .ShouldNotHaveAnyValidationErrors();
            var invalidStock = stock.TestValidate(new GetAiInventoryStockQuery { Page = 0, PageSize = 101 });
            invalidStock.ShouldHaveValidationErrorFor(query => query.Page);
            invalidStock.ShouldHaveValidationErrorFor(query => query.PageSize);

            var movements = new GetAiInventoryMovementsQueryValidator(Options);
            movements.TestValidate(new GetAiInventoryMovementsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                Page = 1,
            })
                .ShouldNotHaveAnyValidationErrors();
            movements.TestValidate(new GetAiInventoryMovementsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 1),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            movements.TestValidate(new GetAiInventoryMovementsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2027, 1, 3),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            var incompleteMovements = movements.TestValidate(new GetAiInventoryMovementsQuery
            {
                From = new DateOnly(2026, 1, 1),
            });
            incompleteMovements.ShouldHaveValidationErrorFor(query => query.To);

            var attendance = new GetAiStaffAttendanceQueryValidator(Options);
            attendance.TestValidate(new GetAiStaffAttendanceQuery { Date = new DateOnly(2026, 1, 1) })
                .ShouldNotHaveAnyValidationErrors();
            attendance.TestValidate(new GetAiStaffAttendanceQuery())
                .ShouldHaveValidationErrorFor(query => query.Date);
            var invalidAttendance = attendance.TestValidate(new GetAiStaffAttendanceQuery
            {
                Date = new DateOnly(2026, 1, 1),
                Page = 0,
                PageSize = 0,
            });
            invalidAttendance.ShouldHaveValidationErrorFor(query => query.Page);
            invalidAttendance.ShouldHaveValidationErrorFor(query => query.PageSize);
        }

        [Fact]
        public async Task StockHandlerResolvesTheCafeLocalDateAndPaging()
        {
            var store = new FakeReadStore();
            var handler = new GetAiInventoryStockQueryHandler(
                store,
                new FakeSettingsReader("Africa/Cairo"),
                new ManualTimeProvider(DateTimeOffset.Parse("2026-12-31T22:30:00Z")),
                Options);

            var result = await handler.Handle(
                new GetAiInventoryStockQuery { BranchId = BranchId, Page = 2 },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var request = Assert.IsType<AiInventoryStockRequest>(store.LastStockRequest);
            Assert.Equal(new DateOnly(2027, 1, 1), request.Today);
            Assert.Equal(BranchId, request.BranchId);
            Assert.Equal(2, request.Page);
            Assert.Equal(20, request.PageSize);
        }

        [Fact]
        public async Task MovementsHandlerResolvesCafeLocalDatesToUtcInstants()
        {
            var store = new FakeReadStore();
            var handler = new GetAiInventoryMovementsQueryHandler(
                store,
                new FakeSettingsReader("Africa/Cairo"),
                Options);

            var result = await handler.Handle(
                new GetAiInventoryMovementsQuery
                {
                    From = new DateOnly(2026, 7, 1),
                    To = new DateOnly(2026, 7, 2),
                    BranchId = BranchId,
                    Page = 3,
                    PageSize = 100,
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var request = Assert.IsType<AiInventoryMovementsRequest>(store.LastMovementsRequest);
            Assert.Equal(new DateTimeOffset(2026, 6, 30, 21, 0, 0, TimeSpan.Zero), request.From);
            Assert.Equal(new DateTimeOffset(2026, 7, 1, 21, 0, 0, TimeSpan.Zero), request.To);
            Assert.Equal(TimeSpan.Zero, request.From.Offset);
            Assert.Equal(TimeSpan.Zero, request.To.Offset);
            Assert.Equal(BranchId, request.BranchId);
            Assert.Equal(3, request.Page);
            Assert.Equal(100, request.PageSize);
        }

        [Fact]
        public async Task AttendanceHandlerResolvesASingleCafeLocalDateToAnExclusiveUtcRange()
        {
            var store = new FakeReadStore();
            var handler = new GetAiStaffAttendanceQueryHandler(
                store,
                new FakeSettingsReader("Africa/Cairo"),
                Options);

            var result = await handler.Handle(
                new GetAiStaffAttendanceQuery
                {
                    Date = new DateOnly(2026, 7, 1),
                    BranchId = BranchId,
                    Page = 2,
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var request = Assert.IsType<AiStaffAttendanceRequest>(store.LastAttendanceRequest);
            Assert.Equal(new DateTimeOffset(2026, 6, 30, 21, 0, 0, TimeSpan.Zero), request.From);
            Assert.Equal(new DateTimeOffset(2026, 7, 1, 21, 0, 0, TimeSpan.Zero), request.To);
            Assert.Equal(TimeSpan.Zero, request.From.Offset);
            Assert.Equal(TimeSpan.Zero, request.To.Offset);
            Assert.Equal(BranchId, request.BranchId);
            Assert.Equal(2, request.Page);
            Assert.Equal(20, request.PageSize);
        }

        [Fact]
        public async Task OperationsHandlersRefuseMissingDatesAndInvalidPlacementsWithoutReading()
        {
            var store = new FakeReadStore();
            var settings = new FakeSettingsReader("UTC");
            var movements = new GetAiInventoryMovementsQueryHandler(store, settings, Options);
            var attendance = new GetAiStaffAttendanceQueryHandler(store, settings, Options);

            var missingMovementsRange = await movements.Handle(
                new GetAiInventoryMovementsQuery { From = new DateOnly(2026, 1, 1) },
                default);
            var missingAttendanceDate = await attendance.Handle(new GetAiStaffAttendanceQuery(), default);

            Assert.Equal(DashboardErrors.InvalidRangeCode, missingMovementsRange.Error!.Code);
            Assert.Equal(DashboardErrors.InvalidRangeCode, missingAttendanceDate.Error!.Code);
            Assert.Null(store.LastMovementsRequest);
            Assert.Null(store.LastAttendanceRequest);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Not/AZone")]
        public async Task OperationsHandlersFailClosedWhenTheCafeTimeZoneIsUnavailable(string? timeZone)
        {
            var store = new FakeReadStore();
            var settings = new FakeSettingsReader(timeZone);
            var stock = new GetAiInventoryStockQueryHandler(
                store,
                settings,
                new ManualTimeProvider(DateTimeOffset.Parse("2026-12-31T10:00:00Z")),
                Options);
            var movements = new GetAiInventoryMovementsQueryHandler(store, settings, Options);
            var attendance = new GetAiStaffAttendanceQueryHandler(store, settings, Options);

            var results = new Result[]
            {
                await stock.Handle(new GetAiInventoryStockQuery(), default),
                await movements.Handle(
                    new GetAiInventoryMovementsQuery
                    {
                        From = new DateOnly(2026, 1, 1),
                        To = new DateOnly(2026, 1, 2),
                    },
                    default),
                await attendance.Handle(
                    new GetAiStaffAttendanceQuery { Date = new DateOnly(2026, 1, 1) },
                    default),
            };

            Assert.All(results, result =>
            {
                Assert.False(result.IsSuccess);
                Assert.Equal(DashboardErrors.TimeZoneUnavailableCode, result.Error!.Code);
            });
            Assert.Null(store.LastStockRequest);
            Assert.Null(store.LastMovementsRequest);
            Assert.Null(store.LastAttendanceRequest);
        }

        private sealed class FakeSettingsReader(string? timezone) : ICafeSettingsReader
        {
            public Task<CafeProfileResponse?> GetAsync(CancellationToken cancellationToken) =>
                Task.FromResult<CafeProfileResponse?>(
                    timezone is null
                        ? null
                        : new CafeProfileResponse
                        {
                            CafeName = "Cafe",
                            LogoMediaReference = null,
                            PrimaryColor = null,
                            SecondaryColor = null,
                            AccentColor = null,
                            ContactPhone = null,
                            ContactEmail = null,
                            ContactAddress = null,
                            Timezone = timezone,
                            Currency = "egp",
                            ConcurrencyToken = "1",
                        });
        }

        private sealed class FakeReadStore : IAiReadStore
        {
            public AiInventoryStockRequest? LastStockRequest { get; private set; }

            public AiInventoryMovementsRequest? LastMovementsRequest { get; private set; }

            public AiStaffAttendanceRequest? LastAttendanceRequest { get; private set; }

            public Task<IReadOnlyList<AiBranchItem>> ListBranchesAsync(CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<AiBranchItem>>([]);

            public Task<OffsetPage<AiOrderItem>> ListOrdersAsync(
                AiOrderListRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiOrderItem>.Create([], request.Page, request.PageSize, null));

            public Task<IReadOnlyList<AiMenuItem>> ListMenuItemsAsync(CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<AiMenuItem>>([]);

            public Task<AiSalesSummarySnapshot> GetSalesSummaryAsync(
                AiSalesSummaryRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(new AiSalesSummarySnapshot([], 0m));

            public Task<OffsetPage<AiSalesItem>> ListSalesItemsAsync(
                AiSalesItemsRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiSalesItem>.Create([], request.Page, request.PageSize, null));

            public Task<OffsetPage<AiPaymentExceptionItem>> ListPaymentExceptionsAsync(
                AiPaymentExceptionsRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiPaymentExceptionItem>.Create([], request.Page, request.PageSize, null));

            public Task<AiWifiSummary> GetWifiSummaryAsync(
                AiWifiSummaryRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(new AiWifiSummary(0, 0, new AiWifiTokenCounts(0, 0, 0, 0), "CafeWide"));

            public Task<OffsetPage<AiInventoryStockItem>> ListInventoryStockAsync(
                AiInventoryStockRequest request,
                CancellationToken cancellationToken)
            {
                LastStockRequest = request;
                return Task.FromResult(OffsetPage<AiInventoryStockItem>.Create([], request.Page, request.PageSize, null));
            }

            public Task<OffsetPage<AiInventoryMovement>> ListInventoryMovementsAsync(
                AiInventoryMovementsRequest request,
                CancellationToken cancellationToken)
            {
                LastMovementsRequest = request;
                return Task.FromResult(OffsetPage<AiInventoryMovement>.Create([], request.Page, request.PageSize, null));
            }

            public Task<OffsetPage<AiStaffAttendanceItem>> ListStaffAttendanceAsync(
                AiStaffAttendanceRequest request,
                CancellationToken cancellationToken)
            {
                LastAttendanceRequest = request;
                return Task.FromResult(OffsetPage<AiStaffAttendanceItem>.Create([], request.Page, request.PageSize, null));
            }
        }
    }
}
