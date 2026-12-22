using CafeHub.Infrastructure.Menu;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    public sealed class MenuExtractionApiMapperTests
    {
        [Fact]
        public void ItemWithoutVariants_UsesTheRegularSizeAndTheItemPrice()
        {
            var response = Response(Category("مشروبات", "Drinks", Item("شاي", "Tea", 12m)));

            var result = MenuExtractionApiMapper.Map(response);

            var row = Assert.Single(result.Items);
            Assert.Equal("مشروبات", row.CategoryName);
            Assert.Null(row.ParentCategoryName);
            Assert.Equal("شاي", row.ProductName);
            Assert.Equal("Regular", row.SizeName);
            Assert.Equal(12m, row.Price);
        }

        [Fact]
        public void ItemWithVariants_BecomesOneRowPerVariantInOrder()
        {
            var variants = new Dictionary<string, decimal?> { ["عادي"] = 45m, ["جامبو"] = 79m };
            var response = Response(Category("قهوة", null, Item("لاتيه", "Latte", null, variants)));

            var result = MenuExtractionApiMapper.Map(response);

            Assert.Equal(2, result.Items.Count);
            Assert.Equal("عادي", result.Items[0].SizeName);
            Assert.Equal(45m, result.Items[0].Price);
            Assert.Equal("جامبو", result.Items[1].SizeName);
            Assert.Equal(79m, result.Items[1].Price);
            Assert.All(result.Items, row => Assert.Equal("لاتيه", row.ProductName));
        }

        [Fact]
        public void VariantWithAnUnreadablePrice_KeepsTheRowWithANullPrice()
        {
            var variants = new Dictionary<string, decimal?> { ["صغير"] = null, ["كبير"] = 30m };
            var response = Response(Category("عصير", null, Item("مانجو", null, null, variants)));

            var result = MenuExtractionApiMapper.Map(response);

            Assert.Equal(2, result.Items.Count);
            Assert.Null(result.Items[0].Price);
            Assert.Equal(30m, result.Items[1].Price);
        }

        [Fact]
        public void ItemWithoutAnyPrice_KeepsOneRowWithANullPrice()
        {
            var response = Response(Category("أكل", null, Item("ساندوتش", null, null)));

            var result = MenuExtractionApiMapper.Map(response);

            var row = Assert.Single(result.Items);
            Assert.Null(row.Price);
            Assert.Equal("Regular", row.SizeName);
        }

        [Theory]
        [InlineData("لاتيه", "Latte", "لاتيه")]
        [InlineData("  لاتيه  ", "Latte", "لاتيه")]
        [InlineData(null, "Latte", "Latte")]
        [InlineData("   ", "  Latte ", "Latte")]
        [InlineData(null, null, null)]
        [InlineData("", "  ", null)]
        public void ProductName_PrefersArabicThenEnglishAndTrims(string? ar, string? en, string? expected)
        {
            var response = Response(Category("Drinks", null, Item(ar, en, 5m)));

            var result = MenuExtractionApiMapper.Map(response);

            Assert.Equal(expected, Assert.Single(result.Items).ProductName);
        }

        [Fact]
        public void CategoryName_FallsBackToEnglishAndMayBeNull()
        {
            var response = Response(
                Category(null, "Drinks", Item("شاي", null, 1m)),
                Category(null, null, Item("قهوة", null, 2m)));

            var result = MenuExtractionApiMapper.Map(response);

            Assert.Equal("Drinks", result.Items[0].CategoryName);
            Assert.Null(result.Items[1].CategoryName);
        }

        [Fact]
        public void MultipleCategories_KeepTheirOrderAndNames()
        {
            var response = Response(
                Category("ساخن", null, Item("شاي", null, 1m)),
                Category("بارد", null, Item("عصير", null, 2m), Item("ليمون", null, 3m)));

            var result = MenuExtractionApiMapper.Map(response);

            Assert.Equal(3, result.Items.Count);
            Assert.Equal("ساخن", result.Items[0].CategoryName);
            Assert.Equal("بارد", result.Items[1].CategoryName);
            Assert.Equal("ليمون", result.Items[2].ProductName);
        }

        [Fact]
        public void MissingOrEmptyMenu_ReturnsNoRows()
        {
            Assert.Empty(MenuExtractionApiMapper.Map(new MenuExtractionApiResponse("r", null, "ok", false)).Items);
            Assert.Empty(MenuExtractionApiMapper.Map(Response()).Items);
            Assert.Empty(MenuExtractionApiMapper.Map(
                new MenuExtractionApiResponse("r", new MenuExtractionApiMenu(null), "ok", false)).Items);
        }

        [Fact]
        public void CategoryWithoutItems_ProducesNoRows()
        {
            var response = Response(new MenuExtractionApiCategory("ساخن", null, null));

            Assert.Empty(MenuExtractionApiMapper.Map(response).Items);
        }

        private static MenuExtractionApiResponse Response(params MenuExtractionApiCategory[] categories) =>
            new("r1", new MenuExtractionApiMenu(categories), "ok", false);

        private static MenuExtractionApiCategory Category(
            string? ar, string? en, params MenuExtractionApiItem[] items) =>
            new(ar, en, items);

        private static MenuExtractionApiItem Item(
            string? ar, string? en, decimal? price, Dictionary<string, decimal?>? variants = null) =>
            new(ar, en, price, variants);
    }
}
