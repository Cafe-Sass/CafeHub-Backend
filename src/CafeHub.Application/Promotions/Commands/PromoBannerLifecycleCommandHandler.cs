using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class PromoBannerLifecycleCommandHandler(
        IPromoBannerStore store,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext)
        : ICommandHandler<DeactivatePromoBannerCommand, PromoBannerResponse>,
            ICommandHandler<ReactivatePromoBannerCommand, PromoBannerResponse>
    {
        public Task<Result<PromoBannerResponse>> Handle(
            DeactivatePromoBannerCommand command, CancellationToken cancellationToken) =>
            ChangeStatusAsync(
                command.Id, PromoBannerStatus.Inactive, command.ConcurrencyToken, cancellationToken);

        public Task<Result<PromoBannerResponse>> Handle(
            ReactivatePromoBannerCommand command, CancellationToken cancellationToken) =>
            ChangeStatusAsync(
                command.Id, PromoBannerStatus.Active, command.ConcurrencyToken, cancellationToken);

        private async Task<Result<PromoBannerResponse>> ChangeStatusAsync(
            Guid id,
            PromoBannerStatus status,
            string concurrencyToken,
            CancellationToken cancellationToken)
        {
            if (!PromotionActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<PromoBannerResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            return await store.ChangeStatusAsync(
                id, status, concurrencyToken, actorId, cancellationToken);
        }
    }
}
