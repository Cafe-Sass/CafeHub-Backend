using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;

namespace CafeHub.UnitTests.Menu.Commands
{
    public sealed class ApplyMenuImportCommandHandlerTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private readonly FakeMenuImportStore store = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task Apply_CreatesTheMissingCategoriesAndProductsOnce()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var existingRoot = new MenuImportCategoryLookup(Guid.NewGuid(), null, "Drinks");
            store.Session = session;
            store.Categories.Add(existingRoot);
            store.SeedDrafts(
                session.Id,
                Draft(session.Id, "Hot Drinks", "Drinks", "Latte", "Regular", 10m),
                Draft(session.Id, "Hot Drinks", "Drinks", "Mocha", "Large", 12m),
                Draft(session.Id, "Bakery", null, "Croissant", "Regular", 5m));
            var sender = new FakeMenuApplySender();

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Equal(MenuImportSessionStatus.Applied.ToString(), result.Value.Status);
            Assert.Equal(2, result.Value.CreatedCategoryCount);
            Assert.Equal(3, result.Value.CreatedProductCount);
            Assert.Equal(2, sender.Categories.Count);
            var child = Assert.Single(sender.Categories, category => category.Name == "Hot Drinks");
            Assert.Equal(existingRoot.Id, child.ParentId);
            Assert.Contains(sender.Categories, category => category.Name == "Bakery" && category.ParentId is null);
            Assert.Equal(3, sender.Products.Count);
            Assert.All(sender.Products, product =>
            {
                Assert.Equal(ProductKind.Food, product.Kind);
                Assert.Empty(product.Addons);
                Assert.Empty(product.Tags);
                var size = Assert.Single(product.Sizes);
                Assert.True(size.IsDefault);
            });
            Assert.Single(store.Applied);
            Assert.Equal(ActorId, session.AppliedBy);
            Assert.Equal(2, session.CreatedCategoryCount);
            Assert.Equal(3, session.CreatedProductCount);
        }

        [Fact]
        public async Task Apply_ReusesExistingTwoLevelCategories()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var root = new MenuImportCategoryLookup(Guid.NewGuid(), null, "Drinks");
            var child = new MenuImportCategoryLookup(Guid.NewGuid(), root.Id, "Hot Drinks");
            store.Session = session;
            store.Categories.Add(root);
            store.Categories.Add(child);
            store.SeedDrafts(session.Id, Draft(session.Id, "Hot Drinks", "Drinks", "Latte", "Regular", 10m));
            var sender = new FakeMenuApplySender();

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Empty(sender.Categories);
            Assert.Equal(0, result.Value.CreatedCategoryCount);
            Assert.Equal(1, result.Value.CreatedProductCount);
            Assert.Equal(child.Id, Assert.Single(sender.Products).CategoryId);
        }

        [Theory]
        [InlineData("invalid-price")]
        [InlineData("duplicate-existing")]
        [InlineData("duplicate-internal")]
        [InlineData("empty")]
        public async Task BlockedApply_CreatesNothing(string condition)
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            store.Session = session;
            switch (condition)
            {
                case "invalid-price":
                    store.SeedDrafts(session.Id, Draft(session.Id, "Drinks", null, "Latte", "Regular", null));
                    break;
                case "duplicate-existing":
                    store.ActiveProductNames.Add("latte");
                    store.SeedDrafts(session.Id, Draft(session.Id, "Drinks", null, "Latte", "Regular", 4m));
                    break;
                case "duplicate-internal":
                    store.SeedDrafts(
                        session.Id,
                        Draft(session.Id, "Drinks", null, "Latte", "Regular", 4m),
                        Draft(session.Id, "Drinks", null, "Latte", "Large", 6m));
                    break;
                default:
                    break;
            }

            var sender = new FakeMenuApplySender();
            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.Equal(MenuImportErrors.DraftInvalid(), result.Error);
            Assert.Empty(sender.Categories);
            Assert.Empty(sender.Products);
            Assert.Empty(store.Applied);
            Assert.Equal(MenuImportSessionStatus.Extracted, session.Status);
        }

        [Fact]
        public async Task AppliedSession_ReturnsTheStoredResultWithoutCreatingAnything()
        {
            var session = Session(MenuImportSessionStatus.Applied);
            store.Session = session;
            var sender = new FakeMenuApplySender();

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Equal(2, result.Value.CreatedCategoryCount);
            Assert.Equal(5, result.Value.CreatedProductCount);
            Assert.Equal(MenuImportSessionStatus.Applied.ToString(), result.Value.Status);
            Assert.Empty(sender.Categories);
            Assert.Empty(sender.Products);
            Assert.Empty(store.Applied);
        }

        [Theory]
        [InlineData(MenuImportSessionStatus.Uploaded)]
        [InlineData(MenuImportSessionStatus.Discarded)]
        [InlineData(MenuImportSessionStatus.Failed)]
        public async Task NonExtractedSession_IsRefused(MenuImportSessionStatus status)
        {
            var session = Session(status);
            store.Session = session;
            var sender = new FakeMenuApplySender();

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.Equal(MenuImportErrors.NotReviewable(), result.Error);
            Assert.Empty(sender.Products);
            Assert.Empty(store.Applied);
        }

        [Fact]
        public async Task UnknownSession_IsNotFound()
        {
            var result = await Handler(new FakeMenuApplySender()).Handle(Command(Guid.NewGuid()), default);

            Assert.Equal(MenuImportErrors.NotFound(), result.Error);
        }

        [Fact]
        public async Task UnavailableActor_IsRejectedBeforeAnyWrite()
        {
            currentUser.IsAuthenticated = false;
            var session = Session(MenuImportSessionStatus.Extracted);
            store.Session = session;
            store.SeedDrafts(session.Id, Draft(session.Id, "Drinks", null, "Latte", "Regular", 4m));
            var sender = new FakeMenuApplySender();

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.Equal(AuthErrors.CurrentTenantUserUnavailable(), result.Error);
            Assert.Empty(sender.Categories);
            Assert.Empty(store.Applied);
        }

        [Fact]
        public async Task CategoryCreationFailure_StopsBeforeProductsAndTheAudit()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            store.Session = session;
            store.SeedDrafts(session.Id, Draft(session.Id, "Drinks", null, "Latte", "Regular", 4m));
            var sender = new FakeMenuApplySender
            {
                CategoryFailure = Error.Conflict("MenuCategories.NameConflict", "Conflict."),
            };

            var result = await Handler(sender).Handle(Command(session.Id), default);

            Assert.Equal("MenuCategories.NameConflict", result.Error!.Code);
            Assert.Empty(sender.Products);
            Assert.Empty(store.Applied);
        }

        private ApplyMenuImportCommandHandler Handler(FakeMenuApplySender sender) =>
            new(store, sender, currentUser, tenantContext, new FixedTimeProvider(Now));

        private static ApplyMenuImportCommand Command(Guid sessionId) =>
            new(sessionId) { IdempotencyKey = "apply-key-123" };

        private static MenuImportDraftItem Draft(
            Guid sessionId,
            string category,
            string? parent,
            string product,
            string size,
            decimal? price) => MenuImportDraftItem.Create(
                Guid.NewGuid(), sessionId, category, parent, product, size, price, null, Now);

        private static MenuImportSession Session(MenuImportSessionStatus status)
        {
            var session = MenuImportSession.Create(
                Guid.NewGuid(), "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/import", ActorId, Now);
            if (status is MenuImportSessionStatus.Extracted or MenuImportSessionStatus.Applied)
            {
                session.MarkExtracted(Now);
            }

            if (status == MenuImportSessionStatus.Applied)
            {
                session.Apply(ActorId, 2, 5, Now);
            }
            else if (status == MenuImportSessionStatus.Discarded)
            {
                session.Discard(Now);
            }
            else if (status == MenuImportSessionStatus.Failed)
            {
                session.MarkFailed(MenuImportErrors.ExtractionFailedCode, Now);
            }

            return session;
        }
    }
}
