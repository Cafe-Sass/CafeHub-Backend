using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Menu.DTOs;

namespace CafeHub.Application.Menu.Commands
{
    public sealed record UpdateMenuImportDraftItemCommand(
        Guid SessionId,
        Guid ItemId,
        string? CategoryName,
        string? ParentCategoryName,
        string? ProductName,
        string? SizeName,
        decimal? Price) : ICommand<MenuImportDraftItemResponse>;
}
