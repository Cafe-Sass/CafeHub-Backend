using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Extraction
{
    internal sealed record MenuImportDraftValues(
        string? CategoryName,
        string? ParentCategoryName,
        string? ProductName,
        string? SizeName,
        decimal? Price,
        string? ValidationErrors);

    internal static class MenuImportDraftValidator
    {
        internal static IReadOnlyList<MenuImportDraftItem> CreateDrafts(
            Guid sessionId,
            MenuExtractionResult extraction,
            IReadOnlySet<string> activeProductNames,
            DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(extraction);
            ArgumentNullException.ThrowIfNull(activeProductNames);

            var drafts = new List<MenuImportDraftItem>(extraction.Items.Count);
            foreach (var item in extraction.Items)
            {
                var values = Validate(item, activeProductNames);
                drafts.Add(MenuImportDraftItem.Create(
                    Guid.CreateVersion7(),
                    sessionId,
                    values.CategoryName,
                    values.ParentCategoryName,
                    values.ProductName,
                    values.SizeName,
                    values.Price,
                    values.ValidationErrors,
                    now));
            }

            return drafts;
        }

        internal static MenuImportDraftValues Validate(
            MenuExtractionItem item, IReadOnlySet<string> activeProductNames)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(activeProductNames);

            var errors = new List<string>();
            var categoryName = RequiredName(
                item.CategoryName, MenuCategory.IsValidName,
                "The category name is required.", "The category name is invalid.", errors);
            var parentCategoryName = OptionalName(
                item.ParentCategoryName, MenuCategory.IsValidName,
                "The parent category name is invalid.", errors);
            var productName = RequiredName(
                item.ProductName, Product.IsValidName,
                "The product name is required.", "The product name is invalid.", errors);
            var sizeName = RequiredName(
                item.SizeName, ProductSize.IsValidName,
                "The size name is required.", "The size name is invalid.", errors);

            var price = item.Price;
            if (price is null)
            {
                errors.Add("The price is required.");
            }
            else if (!ProductSize.IsValidPrice(price.Value))
            {
                errors.Add("The price is invalid.");
                price = null;
            }

            if (productName is not null
                && activeProductNames.Contains(productName.ToLowerInvariant()))
            {
                errors.Add("A product with this name already exists.");
            }

            return new MenuImportDraftValues(
                categoryName,
                parentCategoryName,
                productName,
                sizeName,
                price,
                errors.Count == 0 ? null : string.Join('\n', errors));
        }

        private static string? RequiredName(
            string? value,
            Func<string?, bool> isValid,
            string missingMessage,
            string invalidMessage,
            List<string> errors)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                errors.Add(missingMessage);
                return null;
            }

            if (!isValid(trimmed))
            {
                errors.Add(invalidMessage);
                return null;
            }

            return trimmed;
        }

        private static string? OptionalName(
            string? value,
            Func<string?, bool> isValid,
            string invalidMessage,
            List<string> errors)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return null;
            }

            if (!isValid(trimmed))
            {
                errors.Add(invalidMessage);
                return null;
            }

            return trimmed;
        }
    }
}
