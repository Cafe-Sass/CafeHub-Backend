using CafeHub.Application.Abstractions.Messaging;

namespace CafeHub.Application.Menu.Commands
{
    public sealed record RemoveMenuImportDraftItemCommand(Guid SessionId, Guid ItemId) : ICommand;
}
