using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.DTOs
{
    public sealed record MenuImportDraftItemResponse(
        Guid Id,
        string? CategoryName,
        string? ParentCategoryName,
        string? ProductName,
        string? SizeName,
        decimal? Price,
        string Status,
        IReadOnlyList<string> ValidationErrors)
    {
        public static MenuImportDraftItemResponse From(MenuImportDraftItem item) => new(
            item.Id,
            item.CategoryName,
            item.ParentCategoryName,
            item.ProductName,
            item.SizeName,
            item.Price,
            item.Status.ToString(),
            item.ValidationErrors?.Split('\n') ?? []);
    }
}
