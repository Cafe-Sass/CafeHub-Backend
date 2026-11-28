namespace CafeHub.Application.Menu.Extraction
{
    public sealed record MenuExtractionItem(
        string? CategoryName,
        string? ParentCategoryName,
        string? ProductName,
        string? SizeName,
        decimal? Price);
}
