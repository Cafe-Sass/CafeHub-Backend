using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Ai.DTOs;

namespace CafeHub.Application.Ai.Commands
{
    public sealed record CreateAiServiceKeyCommand(Guid TenantKey, string Name)
        : ICommand<AiServiceKeyCreatedResponse>, IMasterTransactionalCommand;

    public sealed record RotateAiServiceKeyCommand(Guid TenantKey, Guid KeyId)
        : ICommand<AiServiceKeyCreatedResponse>, IMasterTransactionalCommand;

    public sealed record RevokeAiServiceKeyCommand(Guid TenantKey, Guid KeyId)
        : ICommand<AiServiceKeyResponse>, IMasterTransactionalCommand;
}
