using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class CreateMenuImportSessionCommandHandler(
        IMenuImportStore store,
        IMediaUploadService mediaUploadService,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext,
        TimeProvider timeProvider)
        : ICommandHandler<CreateMenuImportSessionCommand, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            CreateMenuImportSessionCommand command, CancellationToken cancellationToken)
        {
            if (!ProductActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<MenuImportSessionResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            if (command.Content is null)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.FileRequired());
            }

            var upload = await mediaUploadService.UploadAsync(
                MediaScope.ForTenant(tenantContext.GetRequired().TenantId),
                MediaPurpose.MenuImport,
                command.Content,
                cancellationToken);
            if (upload.IsFailure)
            {
                return Result.Failure<MenuImportSessionResponse>(upload.Error!);
            }

            var session = MenuImportSession.Create(
                Guid.CreateVersion7(), upload.Value.Key.Value, actorId, timeProvider.GetUtcNow());
            return await store.AddAsync(session, cancellationToken);
        }
    }
}
