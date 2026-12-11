using CafeHub.Application.Menu.Extraction;

namespace CafeHub.Infrastructure.Menu
{
    internal static class MenuExtractionApiMapper
    {
        internal const string DefaultSizeName = "Regular";

        internal static MenuExtractionResult Map(MenuExtractionApiResponse response)
        {
            ArgumentNullException.ThrowIfNull(response);

            var rows = new List<MenuExtractionItem>();
            var categories = response.Menu?.Categories ?? Array.Empty<MenuExtractionApiCategory>();
            foreach (var category in categories)
            {
                var categoryName = PickName(category.NameAr, category.NameEn);
                var items = category.Items ?? Array.Empty<MenuExtractionApiItem>();
                foreach (var item in items)
                {
                    var productName = PickName(item.NameAr, item.NameEn);
                    if (item.Variants is { Count: > 0 })
                    {
                        foreach (var variant in item.Variants)
                        {
                            rows.Add(new MenuExtractionItem(
                                categoryName, null, productName, variant.Key, variant.Value));
                        }
                    }
                    else
                    {
                        rows.Add(new MenuExtractionItem(
                            categoryName, null, productName, DefaultSizeName, item.Price));
                    }
                }
            }

            return new MenuExtractionResult(rows);
        }

        private static string? PickName(string? arabic, string? english)
        {
            var ar = arabic?.Trim();
            if (!string.IsNullOrEmpty(ar))
            {
                return ar;
            }

            var en = english?.Trim();
            return string.IsNullOrEmpty(en) ? null : en;
        }
    }
}
