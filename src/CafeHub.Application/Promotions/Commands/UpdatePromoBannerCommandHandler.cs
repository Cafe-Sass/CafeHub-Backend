using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class UpdatePromoBannerCommandHandler(
        IPromoBannerStore store,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext)
        : ICommandHandler<UpdatePromoBannerCommand, PromoBannerResponse>
    {
        public async Task<Result<PromoBannerResponse>> Handle(
            UpdatePromoBannerCommand command, CancellationToken cancellationToken)
        {
            if (!PromotionActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<PromoBannerResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            return await store.UpdateAsync(
                command.Id,
                command.Title,
                command.Text,
                command.StartsAt,
                command.EndsAt,
                command.ConcurrencyToken,
                actorId,
                cancellationToken);
        }
    }
}
