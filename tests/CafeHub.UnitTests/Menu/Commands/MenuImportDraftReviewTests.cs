using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.Queries;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;

namespace CafeHub.UnitTests.Menu.Commands
{
    public sealed class MenuImportDraftReviewTests
    {
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private readonly FakeMenuImportStore store = new();

        [Fact]
        public async Task Update_RecomputesErrorsAndChangesOnlyThatDraft()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var edited = Draft(session.Id, "Latte");
            var untouched = Draft(session.Id, "Mocha");
            store.Session = session;
            store.SeedDrafts(session.Id, edited, untouched);

            var result = await new UpdateMenuImportDraftItemCommandHandler(store, new FixedTimeProvider(Now))
                .Handle(new UpdateMenuImportDraftItemCommand(
                    session.Id, edited.Id, "Drinks", null, "  ", "Regular", null), default);

            Assert.True(result.IsSuccess);
            Assert.Null(result.Value.ProductName);
            Assert.Null(result.Value.Price);
            Assert.Contains("The product name is required.", result.Value.ValidationErrors);
            Assert.Contains("The price is required.", result.Value.ValidationErrors);
            Assert.Equal("Mocha", untouched.ProductName);
            Assert.Null(untouched.ValidationErrors);
        }

        [Fact]
        public async Task Update_ClearsErrorsWhenTheItemBecomesValid()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var item = MenuImportDraftItem.Create(
                Guid.NewGuid(), session.Id, "Drinks", null, null, "Regular", null,
                "The product name is required.", Now);
            store.Session = session;
            store.SeedDrafts(session.Id, item);

            var result = await new UpdateMenuImportDraftItemCommandHandler(store, new FixedTimeProvider(Now))
                .Handle(new UpdateMenuImportDraftItemCommand(
                    session.Id, item.Id, "Drinks", null, "Latte", "Regular", 4.50m), default);

            Assert.True(result.IsSuccess);
            Assert.Empty(result.Value.ValidationErrors);
            Assert.Equal(4.50m, result.Value.Price);
        }

        [Fact]
        public async Task Update_IsRefusedForANonReviewableSessionOrAnUnknownItem()
        {
            var applied = Session(MenuImportSessionStatus.Applied);
            store.Session = applied;
            store.SeedDrafts(applied.Id, Draft(applied.Id, "Latte"));
            var handler = new UpdateMenuImportDraftItemCommandHandler(store, new FixedTimeProvider(Now));

            var nonReviewable = await handler.Handle(
                new UpdateMenuImportDraftItemCommand(applied.Id, Guid.NewGuid(), "Drinks", null, "Tea", "Regular", 1m),
                default);
            var unknown = await handler.Handle(
                new UpdateMenuImportDraftItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Drinks", null, "Tea", "Regular", 1m),
                default);

            Assert.Equal(MenuImportErrors.NotReviewable(), nonReviewable.Error);
            Assert.Equal(MenuImportErrors.NotFound(), unknown.Error);
        }

        [Fact]
        public async Task Remove_MarksTheItemRemovedAndExcludesItFromTheReviewList()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var removed = Draft(session.Id, "Latte");
            var kept = Draft(session.Id, "Mocha");
            store.Session = session;
            store.SeedDrafts(session.Id, removed, kept);

            var result = await new RemoveMenuImportDraftItemCommandHandler(store, new FixedTimeProvider(Now))
                .Handle(new RemoveMenuImportDraftItemCommand(session.Id, removed.Id), default);
            var items = await new GetMenuImportDraftItemsQueryHandler(store)
                .Handle(new GetMenuImportDraftItemsQuery(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Equal(MenuImportDraftItemStatus.Removed, removed.Status);
            Assert.Equal("Mocha", Assert.Single(items.Value).ProductName);
        }

        [Fact]
        public async Task Remove_IsRefusedForANonReviewableSession()
        {
            var discarded = Session(MenuImportSessionStatus.Discarded);
            store.Session = discarded;
            store.SeedDrafts(discarded.Id, Draft(discarded.Id, "Latte"));

            var result = await new RemoveMenuImportDraftItemCommandHandler(store, new FixedTimeProvider(Now))
                .Handle(new RemoveMenuImportDraftItemCommand(discarded.Id, Guid.NewGuid()), default);

            Assert.Equal(MenuImportErrors.NotReviewable(), result.Error);
        }

        [Fact]
        public async Task GetItems_ReturnsActiveItemsWithTheirErrorsSplit()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            var invalid = MenuImportDraftItem.Create(
                Guid.NewGuid(), session.Id, "Drinks", null, null, "Regular", null,
                "The product name is required.\nThe price is required.", Now);
            var removed = Draft(session.Id, "Mocha");
            removed.Remove(Now);
            store.Session = session;
            store.SeedDrafts(session.Id, invalid, removed);

            var result = await new GetMenuImportDraftItemsQueryHandler(store)
                .Handle(new GetMenuImportDraftItemsQuery(session.Id), default);

            var item = Assert.Single(result.Value);
            Assert.Equal(["The product name is required.", "The price is required."], item.ValidationErrors);
        }

        [Fact]
        public async Task Discard_IsIdempotentAndChangesTheSessionState()
        {
            var session = Session(MenuImportSessionStatus.Extracted);
            store.Session = session;
            var handler = new DiscardMenuImportCommandHandler(store, new FixedTimeProvider(Now));

            var first = await handler.Handle(new DiscardMenuImportCommand(session.Id), default);
            var second = await handler.Handle(new DiscardMenuImportCommand(session.Id), default);

            Assert.True(first.IsSuccess);
            Assert.True(second.IsSuccess);
            Assert.Equal(MenuImportSessionStatus.Discarded, session.Status);
            Assert.Equal(2, store.Saved.Count);
        }

        [Fact]
        public async Task Discard_IsRefusedForAnAppliedSession()
        {
            var applied = Session(MenuImportSessionStatus.Applied);
            store.Session = applied;

            var result = await new DiscardMenuImportCommandHandler(store, new FixedTimeProvider(Now))
                .Handle(new DiscardMenuImportCommand(applied.Id), default);

            Assert.Equal(MenuImportErrors.NotReviewable(), result.Error);
        }

        private static MenuImportDraftItem Draft(Guid sessionId, string productName) => MenuImportDraftItem.Create(
            Guid.NewGuid(), sessionId, "Drinks", null, productName, "Regular", 3m, null, Now);

        private static MenuImportSession Session(MenuImportSessionStatus status)
        {
            var session = MenuImportSession.Create(
                Guid.NewGuid(), "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/import", ActorId, Now);
            if (status == MenuImportSessionStatus.Extracted || status == MenuImportSessionStatus.Applied)
            {
                session.MarkExtracted(Now);
            }

            if (status == MenuImportSessionStatus.Applied)
            {
                session.Apply(ActorId, 1, 1, Now);
            }
            else if (status == MenuImportSessionStatus.Discarded)
            {
                session.Discard(Now);
            }

            return session;
        }
    }
}
