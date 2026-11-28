using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Menu.DTOs;

namespace CafeHub.Application.Menu.Commands
{
    public sealed record ExtractMenuImportCommand(Guid SessionId) : ICommand<MenuImportSessionResponse>;
}
