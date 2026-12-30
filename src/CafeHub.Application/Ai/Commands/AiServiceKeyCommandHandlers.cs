using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Printing;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Ai.Commands
{
    public sealed class CreateAiServiceKeyCommandHandler(
        IAiServiceKeyStore store,
        ITenantStore tenants,
        IPlatformAuditWriter auditWriter,
        ICurrentUser currentUser,
        TimeProvider timeProvider)
        : ICommandHandler<CreateAiServiceKeyCommand, AiServiceKeyCreatedResponse>
    {
        public async Task<Result<AiServiceKeyCreatedResponse>> Handle(
            CreateAiServiceKeyCommand command,
            CancellationToken cancellationToken)
        {
            var tenant = await tenants.FindByIdAsync(command.TenantKey, cancellationToken);
            if (tenant is null)
            {
                return Result.Failure<AiServiceKeyCreatedResponse>(AiErrors.TenantNotFound());
            }

            var rawKey = ConnectorKeys.Generate();
            var now = timeProvider.GetUtcNow();
            var key = AiServiceKey.Create(
                Guid.CreateVersion7(),
                command.TenantKey,
                command.Name,
                ConnectorKeys.Hash(rawKey),
                now,
                currentUser.AdminId);
            store.Add(key);

            auditWriter.Write(new PlatformAuditEntry
            {
                ActorKind = PlatformAuditActorKind.Admin,
                Action = "ai_service_keys.created.succeeded",
                TargetType = "ai_service_key",
                TargetId = key.Id,
                Outcome = PlatformAuditOutcome.Succeeded,
            });

            return Result.Success(new AiServiceKeyCreatedResponse(
                key.Id,
                key.TenantId,
                key.Name,
                key.Status.ToString(),
                rawKey,
                key.CreatedAt));
        }
    }

    public sealed class RotateAiServiceKeyCommandHandler(
        IAiServiceKeyStore store,
        IPlatformAuditWriter auditWriter,
        ICurrentUser currentUser,
        TimeProvider timeProvider)
        : ICommandHandler<RotateAiServiceKeyCommand, AiServiceKeyCreatedResponse>
    {
        public async Task<Result<AiServiceKeyCreatedResponse>> Handle(
            RotateAiServiceKeyCommand command,
            CancellationToken cancellationToken)
        {
            var key = await store.FindByIdAsync(command.TenantKey, command.KeyId, cancellationToken);
            if (key is null)
            {
                return Result.Failure<AiServiceKeyCreatedResponse>(AiErrors.KeyNotFound());
            }

            if (key.Status != AiServiceKeyStatus.Active)
            {
                return Result.Failure<AiServiceKeyCreatedResponse>(AiErrors.KeyRevoked());
            }

            var rawKey = ConnectorKeys.Generate();
            key.Rotate(ConnectorKeys.Hash(rawKey), timeProvider.GetUtcNow(), currentUser.AdminId);

            auditWriter.Write(new PlatformAuditEntry
            {
                ActorKind = PlatformAuditActorKind.Admin,
                Action = "ai_service_keys.rotated.succeeded",
                TargetType = "ai_service_key",
                TargetId = key.Id,
                Outcome = PlatformAuditOutcome.Succeeded,
            });

            return Result.Success(new AiServiceKeyCreatedResponse(
                key.Id,
                key.TenantId,
                key.Name,
                key.Status.ToString(),
                rawKey,
                key.CreatedAt));
        }
    }

    public sealed class RevokeAiServiceKeyCommandHandler(
        IAiServiceKeyStore store,
        IPlatformAuditWriter auditWriter,
        ICurrentUser currentUser,
        TimeProvider timeProvider)
        : ICommandHandler<RevokeAiServiceKeyCommand, AiServiceKeyResponse>
    {
        public async Task<Result<AiServiceKeyResponse>> Handle(
            RevokeAiServiceKeyCommand command,
            CancellationToken cancellationToken)
        {
            var key = await store.FindByIdAsync(command.TenantKey, command.KeyId, cancellationToken);
            if (key is null)
            {
                return Result.Failure<AiServiceKeyResponse>(AiErrors.KeyNotFound());
            }

            if (key.Revoke(timeProvider.GetUtcNow(), currentUser.AdminId))
            {
                auditWriter.Write(new PlatformAuditEntry
                {
                    ActorKind = PlatformAuditActorKind.Admin,
                    Action = "ai_service_keys.revoked.succeeded",
                    TargetType = "ai_service_key",
                    TargetId = key.Id,
                    Outcome = PlatformAuditOutcome.Succeeded,
                });
            }

            return Result.Success(AiServiceKeyResponse.From(key));
        }
    }
}
