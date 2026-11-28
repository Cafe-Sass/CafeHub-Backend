using CafeHub.Application.Menu;
using CafeHub.Infrastructure.Menu;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    public sealed class MenuExtractionProvidersTests
    {
        private const string MediaKey = "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/import";

        [Fact]
        public async Task NotConfiguredProvider_ReturnsTheClosedBusinessError()
        {
            var result = await new NotConfiguredMenuExtractionProvider().ExtractAsync(MediaKey, default);

            Assert.Equal(MenuImportErrors.ProviderNotConfigured(), result.Error);
        }

        [Fact]
        public async Task FakeProvider_ReturnsACompleteDraftItem()
        {
            var result = await new FakeMenuExtractionProvider().ExtractAsync(MediaKey, default);

            Assert.True(result.IsSuccess);
            var item = Assert.Single(result.Value.Items);
            Assert.Equal("Imported menu", item.CategoryName);
            Assert.Null(item.ParentCategoryName);
            Assert.Equal("Imported item", item.ProductName);
            Assert.Equal("Regular", item.SizeName);
            Assert.Equal(1.00m, item.Price);
        }
    }
}
