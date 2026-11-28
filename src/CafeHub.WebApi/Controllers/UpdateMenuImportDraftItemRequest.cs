namespace CafeHub.WebApi.Controllers
{
    public sealed record UpdateMenuImportDraftItemRequest(
        string? CategoryName,
        string? ParentCategoryName,
        string? ProductName,
        string? SizeName,
        decimal? Price);
}
