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
    public sealed class CreateMenuImportFromUploadCommandHandler(
        IMenuImportStore store,
        MediaUploadConfirmationService confirmation,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext,
        TimeProvider timeProvider)
        : ICommandHandler<CreateMenuImportFromUploadCommand, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            CreateMenuImportFromUploadCommand command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!ProductActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<MenuImportSessionResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            var tenant = tenantContext.GetRequired();
            var prepared = await confirmation.PrepareAsync(
                command.UploadId,
                MediaPurpose.MenuImport,
                actorId,
                tenant.TenantId,
                cancellationToken);
            if (prepared.IsFailure)
            {
                return Result.Failure<MenuImportSessionResponse>(prepared.Error!);
            }

            var confirmed = prepared.Value;
            var session = MenuImportSession.Create(
                Guid.CreateVersion7(),
                confirmed.FinalKey.Value,
                actorId,
                timeProvider.GetUtcNow());
            var added = await store.AddAsync(session, cancellationToken);
            if (added.IsFailure)
            {
                await confirmation.DeleteFinalAsync(confirmed, cancellationToken);
                return added;
            }

            await confirmation.CompleteAsync(confirmed, cancellationToken);
            return added;
        }
    }
}
