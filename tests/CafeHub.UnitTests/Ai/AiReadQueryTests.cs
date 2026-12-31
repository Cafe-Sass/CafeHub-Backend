using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Dashboard;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using FluentValidation.TestHelper;

namespace CafeHub.UnitTests.Ai
{
    public sealed class AiReadQueryTests
    {
        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-30T10:00:00Z");

        private static GetAiOrdersQueryValidator Validator() =>
            new(new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 });

        [Fact]
        public void OrdersQueryAcceptsTheDocumentedFiltersAndPaging()
        {
            var validator = Validator();

            validator.TestValidate(new GetAiOrdersQuery())
                .ShouldNotHaveAnyValidationErrors();
            validator.TestValidate(new GetAiOrdersQuery
            {
                Status = "accepted",
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                BranchId = BranchId,
                Page = 2,
                PageSize = 100,
            })
                .ShouldNotHaveAnyValidationErrors();
        }

        [Theory]
        [InlineData("Delivering")]
        [InlineData("1")]
        [InlineData("")]
        public void OrdersQueryRejectsUnknownStatuses(string status)
        {
            Validator().TestValidate(new GetAiOrdersQuery { Status = status })
                .ShouldHaveValidationErrorFor(query => query.Status);
        }

        [Fact]
        public void OrdersQueryRejectsIncompleteOrInvalidDateRanges()
        {
            var validator = Validator();

            validator.TestValidate(new GetAiOrdersQuery { From = new DateOnly(2026, 1, 1) })
                .ShouldHaveValidationErrorFor(query => query.To);
            validator.TestValidate(new GetAiOrdersQuery { To = new DateOnly(2026, 1, 2) })
                .ShouldHaveValidationErrorFor(query => query.From);
            validator.TestValidate(new GetAiOrdersQuery
            {
                From = new DateOnly(2026, 1, 2),
                To = new DateOnly(2026, 1, 2),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            validator.TestValidate(new GetAiOrdersQuery
            {
                From = new DateOnly(2026, 1, 3),
                To = new DateOnly(2026, 1, 2),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            validator.TestValidate(new GetAiOrdersQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2027, 1, 3),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            validator.TestValidate(new GetAiOrdersQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2027, 1, 2),
            })
                .ShouldNotHaveAnyValidationErrors();
        }

        [Fact]
        public void OrdersQueryRejectsPagingOutsideTheConfiguredBounds()
        {
            var validator = Validator();

            validator.TestValidate(new GetAiOrdersQuery { Page = 0 })
                .ShouldHaveValidationErrorFor(query => query.Page);
            validator.TestValidate(new GetAiOrdersQuery { PageSize = 0 })
                .ShouldHaveValidationErrorFor(query => query.PageSize);
            validator.TestValidate(new GetAiOrdersQuery { PageSize = 101 })
                .ShouldHaveValidationErrorFor(query => query.PageSize);
        }

        [Fact]
        public async Task OrdersHandlerResolvesPagingAndParsesTheStatusFilter()
        {
            var store = new FakeReadStore();
            var handler = new GetAiOrdersQueryHandler(
                store,
                new FakeSettingsReader("Asia/Tokyo"),
                new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 });

            var result = await handler.Handle(
                new GetAiOrdersQuery
                {
                    Status = "accepted",
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    BranchId = BranchId,
                    Page = 3,
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(3, store.LastOrderRequest!.Page);
            Assert.Equal(20, store.LastOrderRequest.PageSize);
            Assert.Equal(OrderStatus.Accepted, store.LastOrderRequest.Status);
            Assert.Equal(BranchId, store.LastOrderRequest.BranchId);
        }

        [Fact]
        public async Task OrdersHandlerResolvesCafeLocalDatesToUtcInstants()
        {
            var store = new FakeReadStore();
            var handler = new GetAiOrdersQueryHandler(
                store,
                new FakeSettingsReader("Asia/Tokyo"),
                new PaginationOptions());

            var result = await handler.Handle(
                new GetAiOrdersQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(
                new DateTimeOffset(2025, 12, 31, 15, 0, 0, TimeSpan.Zero),
                store.LastOrderRequest!.From);
            Assert.Equal(
                new DateTimeOffset(2026, 1, 1, 15, 0, 0, TimeSpan.Zero),
                store.LastOrderRequest.To);
            Assert.Equal(TimeSpan.Zero, store.LastOrderRequest.From!.Value.Offset);
            Assert.Equal(TimeSpan.Zero, store.LastOrderRequest.To!.Value.Offset);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Not/AZone")]
        public async Task OrdersHandlerFailsClosedWhenTheCafeTimeZoneIsUnavailable(string? timeZone)
        {
            var store = new FakeReadStore();
            var handler = new GetAiOrdersQueryHandler(store, new FakeSettingsReader(timeZone), new PaginationOptions());

            var result = await handler.Handle(
                new GetAiOrdersQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                },
                default);

            Assert.False(result.IsSuccess);
            Assert.Equal(DashboardErrors.TimeZoneUnavailableCode, result.Error!.Code);
            Assert.Null(store.LastOrderRequest);
        }

        [Fact]
        public async Task OrdersHandlerRefusesAnUnknownStatusWithoutReading()
        {
            var store = new FakeReadStore();
            var handler = new GetAiOrdersQueryHandler(store, new FakeSettingsReader("UTC"), new PaginationOptions());

            var result = await handler.Handle(new GetAiOrdersQuery { Status = "Delivering" }, default);

            Assert.False(result.IsSuccess);
            Assert.Equal(AiErrors.StatusInvalidCode, result.Error!.Code);
            Assert.Null(store.LastOrderRequest);
        }

        [Fact]
        public async Task BranchesAndMenuHandlersReturnTheStoreProjection()
        {
            var branch = new AiBranchItem(BranchId, "Main", "Always open", "Active", "Active");
            var item = new AiMenuItem(
                Guid.NewGuid(), "Latte", Guid.NewGuid(), "Drinks", 12.5m, "egp", true);
            var store = new FakeReadStore { Branches = [branch], MenuItems = [item] };

            var branches = await new GetAiBranchesQueryHandler(store).Handle(new GetAiBranchesQuery(), default);
            var menu = await new GetAiMenuItemsQueryHandler(store).Handle(new GetAiMenuItemsQuery(), default);

            Assert.True(branches.IsSuccess);
            Assert.Equal(branch, Assert.Single(branches.Value));
            Assert.True(menu.IsSuccess);
            Assert.Equal(item, Assert.Single(menu.Value));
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

        [Fact]
        public void AnalyticsValidatorsRequireDatesKnownFiltersAndPagingBounds()
        {
            var options = new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 };
            var summaryValidator = new GetAiSalesSummaryQueryValidator();

            summaryValidator.TestValidate(new GetAiSalesSummaryQuery { GroupBy = "day" })
                .ShouldHaveValidationErrorFor(query => query.From);
            summaryValidator.TestValidate(new GetAiSalesSummaryQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                GroupBy = "week",
            })
                .ShouldHaveValidationErrorFor(query => query.GroupBy);
            summaryValidator.TestValidate(new GetAiSalesSummaryQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                GroupBy = "HOUR",
            })
                .ShouldNotHaveAnyValidationErrors();

            var itemsValidator = new GetAiSalesItemsQueryValidator(options);
            itemsValidator.TestValidate(new GetAiSalesItemsQuery
            {
                From = new DateOnly(2026, 1, 2),
                To = new DateOnly(2026, 1, 2),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            var invalidItems = itemsValidator.TestValidate(new GetAiSalesItemsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                Page = 0,
                PageSize = 101,
            });
            invalidItems.ShouldHaveValidationErrorFor(query => query.Page);
            invalidItems.ShouldHaveValidationErrorFor(query => query.PageSize);
            itemsValidator.TestValidate(new GetAiSalesItemsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                Page = 1,
                PageSize = 100,
            })
                .ShouldNotHaveAnyValidationErrors();

            var exceptionsValidator = new GetAiPaymentExceptionsQueryValidator(options);
            exceptionsValidator.TestValidate(new GetAiPaymentExceptionsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                Status = "Rejected",
            })
                .ShouldHaveValidationErrorFor(query => query.Status);
            exceptionsValidator.TestValidate(new GetAiPaymentExceptionsQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
                Status = "rejectedproof",
            })
                .ShouldNotHaveAnyValidationErrors();

            var wifiValidator = new GetAiWifiSummaryQueryValidator();
            wifiValidator.TestValidate(new GetAiWifiSummaryQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2027, 1, 3),
            })
                .ShouldHaveValidationErrorFor(query => query.To);
            wifiValidator.TestValidate(new GetAiWifiSummaryQuery
            {
                From = new DateOnly(2026, 1, 1),
                To = new DateOnly(2026, 1, 2),
            })
                .ShouldNotHaveAnyValidationErrors();
        }

        [Fact]
        public async Task SalesSummaryHandlerFillsDayBucketsAndKeepsCollectedSeparate()
        {
            var store = new FakeReadStore
            {
                SalesSummary = new AiSalesSummarySnapshot(
                    [new AiSalesBucket("2026-01-01", 42.5m, 3)],
                    17.25m),
            };
            var handler = new GetAiSalesSummaryQueryHandler(
                store,
                new FakeSettingsReader("Asia/Tokyo"));

            var result = await handler.Handle(
                new GetAiSalesSummaryQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 3),
                    BranchId = BranchId,
                    GroupBy = "DAY",
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(new DateTimeOffset(2025, 12, 31, 15, 0, 0, TimeSpan.Zero), store.LastSalesSummaryRequest!.From);
            Assert.Equal(new DateTimeOffset(2026, 1, 2, 15, 0, 0, TimeSpan.Zero), store.LastSalesSummaryRequest.To);
            Assert.Equal(TimeSpan.Zero, store.LastSalesSummaryRequest.From.Offset);
            Assert.Contains("Tokyo", store.LastSalesSummaryRequest.TimeZoneId, StringComparison.Ordinal);
            Assert.Equal("day", store.LastSalesSummaryRequest.GroupBy);
            Assert.Equal(BranchId, store.LastSalesSummaryRequest.BranchId);

            Assert.Equal("day", result.Value.GroupBy);
            Assert.Equal(42.5m, result.Value.Sales);
            Assert.Equal(3, result.Value.Orders);
            Assert.Equal(17.25m, result.Value.Collected);
            Assert.Equal(2, result.Value.Buckets.Count);
            Assert.Equal(new AiSalesBucket("2026-01-01", 42.5m, 3), result.Value.Buckets[0]);
            Assert.Equal(new AiSalesBucket("2026-01-02", 0m, 0), result.Value.Buckets[1]);
        }

        [Fact]
        public async Task SalesSummaryHandlerFillsAllHourBuckets()
        {
            var store = new FakeReadStore
            {
                SalesSummary = new AiSalesSummarySnapshot(
                    [new AiSalesBucket("09", 12m, 1), new AiSalesBucket("23", 8m, 2)],
                    0m),
            };
            var handler = new GetAiSalesSummaryQueryHandler(store, new FakeSettingsReader("UTC"));

            var result = await handler.Handle(
                new GetAiSalesSummaryQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    GroupBy = "hour",
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal("hour", store.LastSalesSummaryRequest!.GroupBy);
            Assert.Equal(24, result.Value.Buckets.Count);
            Assert.Equal(new AiSalesBucket("09", 12m, 1), result.Value.Buckets[9]);
            Assert.Equal(new AiSalesBucket("23", 8m, 2), result.Value.Buckets[23]);
            Assert.Equal(new AiSalesBucket("00", 0m, 0), result.Value.Buckets[0]);
            Assert.Equal(20m, result.Value.Sales);
            Assert.Equal(3, result.Value.Orders);
        }

        [Fact]
        public async Task PagedAnalyticsHandlersPassResolvedPagingAndCanonicalStatus()
        {
            var options = new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 };
            var store = new FakeReadStore();
            var itemsHandler = new GetAiSalesItemsQueryHandler(store, new FakeSettingsReader("UTC"), options);
            var exceptionsHandler = new GetAiPaymentExceptionsQueryHandler(store, new FakeSettingsReader("UTC"), options);

            var items = await itemsHandler.Handle(
                new GetAiSalesItemsQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    BranchId = BranchId,
                    Page = 3,
                },
                default);
            var exceptions = await exceptionsHandler.Handle(
                new GetAiPaymentExceptionsQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    BranchId = BranchId,
                    Status = "rejectedproof",
                    Page = 2,
                    PageSize = 100,
                },
                default);

            Assert.True(items.IsSuccess, items.Error?.Code);
            Assert.Equal(3, store.LastSalesItemsRequest!.Page);
            Assert.Equal(20, store.LastSalesItemsRequest.PageSize);
            Assert.Equal(BranchId, store.LastSalesItemsRequest.BranchId);
            Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), store.LastSalesItemsRequest.From);
            Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), store.LastSalesItemsRequest.To);

            Assert.True(exceptions.IsSuccess, exceptions.Error?.Code);
            Assert.Equal(2, store.LastExceptionsRequest!.Page);
            Assert.Equal(100, store.LastExceptionsRequest.PageSize);
            Assert.Equal("RejectedProof", store.LastExceptionsRequest.Status);
            Assert.Equal(BranchId, store.LastExceptionsRequest.BranchId);
        }

        [Fact]
        public async Task AnalyticsHandlersRefuseInvalidFiltersAndMissingDatesWithoutReading()
        {
            var options = new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 };
            var store = new FakeReadStore();
            var summary = new GetAiSalesSummaryQueryHandler(store, new FakeSettingsReader("UTC"));
            var exceptions = new GetAiPaymentExceptionsQueryHandler(store, new FakeSettingsReader("UTC"), options);
            var wifi = new GetAiWifiSummaryQueryHandler(store, new FakeSettingsReader("UTC"));

            var badGroup = await summary.Handle(
                new GetAiSalesSummaryQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    GroupBy = "week",
                },
                default);
            var missingDates = await summary.Handle(new GetAiSalesSummaryQuery { GroupBy = "day" }, default);
            var badStatus = await exceptions.Handle(
                new GetAiPaymentExceptionsQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    Status = "Rejected",
                },
                default);
            var wifiMissingDates = await wifi.Handle(new GetAiWifiSummaryQuery(), default);

            Assert.Equal(AiErrors.GroupByInvalidCode, badGroup.Error!.Code);
            Assert.Equal(DashboardErrors.InvalidRangeCode, missingDates.Error!.Code);
            Assert.Equal(AiErrors.ExceptionStatusInvalidCode, badStatus.Error!.Code);
            Assert.Equal(DashboardErrors.InvalidRangeCode, wifiMissingDates.Error!.Code);
            Assert.Null(store.LastSalesSummaryRequest);
            Assert.Null(store.LastExceptionsRequest);
            Assert.Null(store.LastWifiRequest);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Not/AZone")]
        public async Task AnalyticsHandlersFailClosedWhenTheCafeTimeZoneIsUnavailable(string? timeZone)
        {
            var options = new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 };
            var store = new FakeReadStore();
            var settings = new FakeSettingsReader(timeZone);
            var summary = new GetAiSalesSummaryQueryHandler(store, settings);
            var items = new GetAiSalesItemsQueryHandler(store, settings, options);
            var exceptions = new GetAiPaymentExceptionsQueryHandler(store, settings, options);
            var wifi = new GetAiWifiSummaryQueryHandler(store, settings);

            var results = new Result[]
            {
                await summary.Handle(
                    new GetAiSalesSummaryQuery
                    {
                        From = new DateOnly(2026, 1, 1),
                        To = new DateOnly(2026, 1, 2),
                        GroupBy = "day",
                    },
                    default),
                await items.Handle(
                    new GetAiSalesItemsQuery
                    {
                        From = new DateOnly(2026, 1, 1),
                        To = new DateOnly(2026, 1, 2),
                    },
                    default),
                await exceptions.Handle(
                    new GetAiPaymentExceptionsQuery
                    {
                        From = new DateOnly(2026, 1, 1),
                        To = new DateOnly(2026, 1, 2),
                    },
                    default),
                await wifi.Handle(
                    new GetAiWifiSummaryQuery
                    {
                        From = new DateOnly(2026, 1, 1),
                        To = new DateOnly(2026, 1, 2),
                    },
                    default),
            };

            Assert.All(results, result =>
            {
                Assert.False(result.IsSuccess);
                Assert.Equal(DashboardErrors.TimeZoneUnavailableCode, result.Error!.Code);
            });
            Assert.Null(store.LastSalesSummaryRequest);
            Assert.Null(store.LastSalesItemsRequest);
            Assert.Null(store.LastExceptionsRequest);
            Assert.Null(store.LastWifiRequest);
        }

        [Fact]
        public async Task WifiSummaryHandlerReturnsStoreCounts()
        {
            var summary = new AiWifiSummary(
                7,
                3,
                new AiWifiTokenCounts(4, 2, 1, 7),
                "CafeWide");
            var store = new FakeReadStore { WifiSummary = summary };
            var handler = new GetAiWifiSummaryQueryHandler(store, new FakeSettingsReader("UTC"));

            var result = await handler.Handle(
                new GetAiWifiSummaryQuery
                {
                    From = new DateOnly(2026, 1, 1),
                    To = new DateOnly(2026, 1, 2),
                    BranchId = BranchId,
                },
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(summary, result.Value);
            Assert.Equal(BranchId, store.LastWifiRequest!.BranchId);
        }

        private sealed class FakeReadStore : IAiReadStore
        {
            public IReadOnlyList<AiBranchItem> Branches { get; init; } = [];

            public IReadOnlyList<AiMenuItem> MenuItems { get; init; } = [];

            public AiSalesSummarySnapshot SalesSummary { get; init; } = new([], 0m);

            public AiWifiSummary WifiSummary { get; init; } =
                new(0, 0, new AiWifiTokenCounts(0, 0, 0, 0), "CafeWide");

            public AiOrderListRequest? LastOrderRequest { get; private set; }

            public AiSalesSummaryRequest? LastSalesSummaryRequest { get; private set; }

            public AiSalesItemsRequest? LastSalesItemsRequest { get; private set; }

            public AiPaymentExceptionsRequest? LastExceptionsRequest { get; private set; }

            public AiWifiSummaryRequest? LastWifiRequest { get; private set; }

            public Task<IReadOnlyList<AiBranchItem>> ListBranchesAsync(CancellationToken cancellationToken) =>
                Task.FromResult(Branches);

            public Task<OffsetPage<AiOrderItem>> ListOrdersAsync(
                AiOrderListRequest request,
                CancellationToken cancellationToken)
            {
                LastOrderRequest = request;
                return Task.FromResult(OffsetPage<AiOrderItem>.Create([], request.Page, request.PageSize, null));
            }

            public Task<IReadOnlyList<AiMenuItem>> ListMenuItemsAsync(CancellationToken cancellationToken) =>
                Task.FromResult(MenuItems);

            public Task<AiSalesSummarySnapshot> GetSalesSummaryAsync(
                AiSalesSummaryRequest request,
                CancellationToken cancellationToken)
            {
                LastSalesSummaryRequest = request;
                return Task.FromResult(SalesSummary);
            }

            public Task<OffsetPage<AiSalesItem>> ListSalesItemsAsync(
                AiSalesItemsRequest request,
                CancellationToken cancellationToken)
            {
                LastSalesItemsRequest = request;
                return Task.FromResult(OffsetPage<AiSalesItem>.Create([], request.Page, request.PageSize, null));
            }

            public Task<OffsetPage<AiPaymentExceptionItem>> ListPaymentExceptionsAsync(
                AiPaymentExceptionsRequest request,
                CancellationToken cancellationToken)
            {
                LastExceptionsRequest = request;
                return Task.FromResult(
                    OffsetPage<AiPaymentExceptionItem>.Create([], request.Page, request.PageSize, null));
            }

            public Task<AiWifiSummary> GetWifiSummaryAsync(
                AiWifiSummaryRequest request,
                CancellationToken cancellationToken)
            {
                LastWifiRequest = request;
                return Task.FromResult(WifiSummary);
            }

            public Task<OffsetPage<AiInventoryStockItem>> ListInventoryStockAsync(
                AiInventoryStockRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiInventoryStockItem>.Create([], request.Page, request.PageSize, null));

            public Task<OffsetPage<AiInventoryMovement>> ListInventoryMovementsAsync(
                AiInventoryMovementsRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiInventoryMovement>.Create([], request.Page, request.PageSize, null));

            public Task<OffsetPage<AiStaffAttendanceItem>> ListStaffAttendanceAsync(
                AiStaffAttendanceRequest request,
                CancellationToken cancellationToken) =>
                Task.FromResult(OffsetPage<AiStaffAttendanceItem>.Create([], request.Page, request.PageSize, null));
        }
    }
}
