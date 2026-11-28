using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Menu
{
    public sealed class MenuImportDraftItemTests
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Update_ReplacesValuesAndRecomputesNormalization()
        {
            var item = Draft();

            item.Update("  Drinks ", " ", "  Latte  ", " Large ", 7.50m, "error", Now.AddMinutes(1));

            Assert.Equal("Drinks", item.CategoryName);
            Assert.Null(item.ParentCategoryName);
            Assert.Equal("Latte", item.ProductName);
            Assert.Equal("Large", item.SizeName);
            Assert.Equal(7.50m, item.Price);
            Assert.Equal("error", item.ValidationErrors);
            Assert.Equal(Now.AddMinutes(1), item.UpdatedAt);
        }

        [Fact]
        public void Update_RejectsOverPrecisionPrices()
        {
            var item = Draft();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                item.Update("Drinks", null, "Latte", "Regular", 1.005m, null, Now));
        }

        [Fact]
        public void Update_RejectsANonActiveItem()
        {
            var item = Draft();
            item.Remove(Now);

            Assert.Throws<InvalidOperationException>(() =>
                item.Update("Drinks", null, "Latte", "Regular", 1m, null, Now));
        }

        [Fact]
        public void Remove_IsIdempotentAndBlocksApply()
        {
            var item = Draft();

            Assert.True(item.Remove(Now));
            Assert.False(item.Remove(Now));
            Assert.Equal(MenuImportDraftItemStatus.Removed, item.Status);
            Assert.Throws<InvalidOperationException>(() => item.MarkApplied(Now));
        }

        [Fact]
        public void MarkApplied_RequiresAnActiveItemAndMovesItOnce()
        {
            var item = Draft();

            Assert.True(item.MarkApplied(Now));
            Assert.Equal(MenuImportDraftItemStatus.Applied, item.Status);
            Assert.Throws<InvalidOperationException>(() => item.MarkApplied(Now));
        }

        private static MenuImportDraftItem Draft() => MenuImportDraftItem.Create(
            Guid.NewGuid(), Guid.NewGuid(), "Drinks", null, "Tea", "Regular", 3m, null, Now);
    }
}
