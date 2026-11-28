using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions;
using CafeHub.Application.Promotions.Commands;
using CafeHub.Application.Promotions.Queries;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class PromoBannerManagementTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private readonly FakePromoBannerStore store = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task Update_ForwardsTheEditableFieldsAndTheActor()
        {
            var id = Guid.NewGuid();
            var command = new UpdatePromoBannerCommand(
                id, "Offer", "Half price", Now.AddDays(1), Now.AddDays(2), "7");

            var result = await new UpdatePromoBannerCommandHandler(store, currentUser, tenantContext)
                .Handle(command, default);

            Assert.True(result.IsSuccess);
            var call = Assert.Single(store.Updated);
            Assert.Equal(id, call.Id);
            Assert.Equal("Offer", call.Title);
            Assert.Equal("Half price", call.Text);
            Assert.Equal("7", call.ConcurrencyToken);
            Assert.Equal(ActorId, call.ActorId);
        }

        [Fact]
        public async Task Reorder_ForwardsTheOrderedIdsAndTheActor()
        {
            var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };

            var result = await new ReorderPromoBannersCommandHandler(store, currentUser, tenantContext)
                .Handle(new ReorderPromoBannersCommand(ids), default);

            Assert.True(result.IsSuccess);
            var call = Assert.Single(store.Reordered);
            Assert.Equal(ids, call.OrderedIds);
            Assert.Equal(ActorId, call.ActorId);
        }

        [Fact]
        public async Task Lifecycle_ForwardsTheRequestedStatus()
        {
            var id = Guid.NewGuid();
            var handler = new PromoBannerLifecycleCommandHandler(store, currentUser, tenantContext);

            await handler.Handle(new DeactivatePromoBannerCommand(id, "3"), default);
            await handler.Handle(new ReactivatePromoBannerCommand(id, "4"), default);

            Assert.Equal(2, store.StatusChanges.Count);
            Assert.Equal(PromoBannerStatus.Inactive, store.StatusChanges[0].Status);
            Assert.Equal(PromoBannerStatus.Active, store.StatusChanges[1].Status);
            Assert.All(store.StatusChanges, call => Assert.Equal(ActorId, call.ActorId));
        }

        [Fact]
        public async Task ManagementCommands_FailWhenTheTenantActorIsUnavailable()
        {
            currentUser.IsAuthenticated = false;
            var handler = new UpdatePromoBannerCommandHandler(store, currentUser, tenantContext);

            var result = await handler.Handle(
                new UpdatePromoBannerCommand(Guid.NewGuid(), "Offer", "Half price", null, null, "1"), default);

            Assert.Equal(AuthErrors.CurrentTenantUserUnavailable(), result.Error);
            Assert.Empty(store.Updated);
        }

        [Fact]
        public async Task Get_ReturnsNotFoundForAnUnknownBanner()
        {
            var result = await new GetPromoBannerQueryHandler(store)
                .Handle(new GetPromoBannerQuery(Guid.NewGuid()), default);

            Assert.Equal(PromotionsErrors.NotFound(), result.Error);
        }

        [Fact]
        public async Task GetAndList_ReturnTheManagerView()
        {
            var banner = FakePromoBannerStore.Banner();
            store.Banners.Add(banner);

            var get = await new GetPromoBannerQueryHandler(store)
                .Handle(new GetPromoBannerQuery(banner.Id), default);
            var list = await new ListPromoBannersQueryHandler(
                    store, new PaginationOptions { DefaultPageSize = 20, MaxPageSize = 100 })
                .Handle(new ListPromoBannersQuery(new OffsetPageRequest { Page = 2, PageSize = 5 }), default);

            Assert.Same(banner, get.Value);
            Assert.Same(banner, Assert.Single(list.Value.Items));
            var call = Assert.Single(store.Listed);
            Assert.Equal((2, 5), (call.Page, call.PageSize));
        }
    }
}
