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

        private sealed class FakeReadStore : IAiReadStore
        {
            public IReadOnlyList<AiBranchItem> Branches { get; init; } = [];

            public IReadOnlyList<AiMenuItem> MenuItems { get; init; } = [];

            public AiOrderListRequest? LastOrderRequest { get; private set; }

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
        }
    }
}
