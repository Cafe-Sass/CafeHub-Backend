using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Tenancy;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class ReorderPromoBannersCommandHandler(
        IPromoBannerStore store,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext)
        : ICommandHandler<ReorderPromoBannersCommand, IReadOnlyList<PromoBannerResponse>>
    {
        public async Task<Result<IReadOnlyList<PromoBannerResponse>>> Handle(
            ReorderPromoBannersCommand command, CancellationToken cancellationToken)
        {
            if (!PromotionActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<IReadOnlyList<PromoBannerResponse>>(
                    AuthErrors.CurrentTenantUserUnavailable());
            }

            return await store.ReorderAsync(command.OrderedIds, actorId, cancellationToken);
        }
    }
}
