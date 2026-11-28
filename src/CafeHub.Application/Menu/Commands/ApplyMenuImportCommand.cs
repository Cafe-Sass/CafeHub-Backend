using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Idempotency;
using CafeHub.Application.Menu.DTOs;

namespace CafeHub.Application.Menu.Commands
{
    public sealed record ApplyMenuImportCommand(Guid SessionId)
        : ICommand<MenuImportSessionResponse>, IIdempotentCommand, ITenantTransactionalCommand
    {
        public string? IdempotencyKey { get; set; }
    }
}
