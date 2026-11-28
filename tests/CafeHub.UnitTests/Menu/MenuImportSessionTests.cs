using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Menu
{
    public sealed class MenuImportSessionTests
    {
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Create_StartsUploadedWithNoAppliedCounts()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "tenants/acme/menu.pdf", ActorId, Now);

            Assert.Equal(MenuImportSessionStatus.Uploaded, session.Status);
            Assert.Equal(ActorId, session.CreatedBy);
            Assert.Null(session.AppliedBy);
            Assert.Null(session.AppliedAt);
            Assert.Null(session.FailureCode);
            Assert.Equal(0, session.CreatedCategoryCount);
            Assert.Equal(0, session.CreatedProductCount);
            Assert.Equal(Now, session.CreatedAt);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Create_RejectsAMissingMediaKey(string? mediaKey)
        {
            Assert.Throws<ArgumentException>(() =>
                MenuImportSession.Create(Guid.NewGuid(), mediaKey!, ActorId, Now));
        }

        [Fact]
        public void Extracted_IsReachableFromUploadedAndFailedAndClearsTheFailure()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "key", ActorId, Now);
            session.MarkFailed("MenuImports.ExtractionFailed", Now);

            session.MarkExtracted(Now.AddMinutes(1));

            Assert.Equal(MenuImportSessionStatus.Extracted, session.Status);
            Assert.Null(session.FailureCode);
        }

        [Fact]
        public void Failed_RequiresAClosedCode()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "key", ActorId, Now);

            Assert.Throws<ArgumentException>(() => session.MarkFailed(" ", Now));
            session.MarkFailed("MenuImports.ExtractionFailed", Now);

            Assert.Equal(MenuImportSessionStatus.Failed, session.Status);
            Assert.Equal("MenuImports.ExtractionFailed", session.FailureCode);
        }

        [Fact]
        public void Discard_IsIdempotentAndBlocksExtractionAndApply()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "key", ActorId, Now);

            Assert.True(session.Discard(Now));
            Assert.False(session.Discard(Now));
            Assert.Throws<InvalidOperationException>(() => session.MarkExtracted(Now));
            Assert.Throws<InvalidOperationException>(() =>
                session.Apply(ActorId, 1, 1, Now));
        }

        [Fact]
        public void Apply_OnlyAcceptsAnExtractedSessionAndRecordsCounts()
        {
            var session = MenuImportSession.Create(Guid.NewGuid(), "key", ActorId, Now);
            Assert.Throws<InvalidOperationException>(() => session.Apply(ActorId, 1, 1, Now));

            session.MarkExtracted(Now);
            session.Apply(ActorId, 2, 5, Now.AddMinutes(2));

            Assert.Equal(MenuImportSessionStatus.Applied, session.Status);
            Assert.Equal(ActorId, session.AppliedBy);
            Assert.Equal(Now.AddMinutes(2), session.AppliedAt);
            Assert.Equal(2, session.CreatedCategoryCount);
            Assert.Equal(5, session.CreatedProductCount);
            Assert.Throws<InvalidOperationException>(() => session.Discard(Now));
            Assert.Throws<InvalidOperationException>(() => session.Apply(ActorId, 2, 5, Now));
        }

        [Fact]
        public void DraftItem_NormalizesBlankValuesToMissingAndKeepsValidationErrors()
        {
            var item = MenuImportDraftItem.Create(
                Guid.NewGuid(), Guid.NewGuid(), "  Drinks  ", " ", null, "Regular", 12.50m,
                "The product name is required.", Now);

            Assert.Equal("Drinks", item.CategoryName);
            Assert.Null(item.ParentCategoryName);
            Assert.Null(item.ProductName);
            Assert.Equal("Regular", item.SizeName);
            Assert.Equal(12.50m, item.Price);
            Assert.Equal(MenuImportDraftItemStatus.Active, item.Status);
            Assert.Equal("The product name is required.", item.ValidationErrors);
        }

        [Fact]
        public void DraftItem_RejectsOutOfRangePricesAndOversizedNames()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MenuImportDraftItem.Create(
                Guid.NewGuid(), Guid.NewGuid(), "Drinks", null, "Latte", "Regular", -1m, null, Now));
            Assert.Throws<ArgumentException>(() => MenuImportDraftItem.Create(
                Guid.NewGuid(), Guid.NewGuid(), "Drinks", null, new string('a', 97), "Regular", 1m, null, Now));
            Assert.Throws<ArgumentException>(() => MenuImportDraftItem.Create(
                Guid.NewGuid(), Guid.NewGuid(), "Drinks", null, "Latte", new string('a', 33), 1m, null, Now));
        }
    }
}
