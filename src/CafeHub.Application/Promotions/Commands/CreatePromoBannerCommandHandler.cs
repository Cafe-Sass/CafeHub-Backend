using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class CreatePromoBannerCommandHandler(
        IPromoBannerStore store,
        IMediaUploadService mediaUploadService,
        IMediaStorage mediaStorage,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext,
        TimeProvider timeProvider)
        : ICommandHandler<CreatePromoBannerCommand, PromoBannerResponse>
    {
        public async Task<Result<PromoBannerResponse>> Handle(
            CreatePromoBannerCommand command, CancellationToken cancellationToken)
        {
            if (!PromotionActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<PromoBannerResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            if (command.Image is null)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.ImageRequired());
            }

            if (await store.CountActiveAsync(cancellationToken) >= PromoBanner.MaximumActiveBanners)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.LimitReached());
            }

            var upload = await mediaUploadService.UploadAsync(
                MediaScope.ForTenant(tenantContext.GetRequired().TenantId),
                MediaPurpose.BrandingImage,
                command.Image,
                cancellationToken);
            if (upload.IsFailure)
            {
                return Result.Failure<PromoBannerResponse>(upload.Error!);
            }

            var banner = PromoBanner.Create(
                Guid.CreateVersion7(),
                command.Title,
                command.Text,
                upload.Value.Key.Value,
                command.StartsAt,
                command.EndsAt,
                command.SortOrder,
                timeProvider.GetUtcNow(),
                actorId);
            var created = await store.CreateAsync(banner, cancellationToken);
            if (created.IsFailure)
            {
                await mediaStorage.DeleteAsync(upload.Value.Key, cancellationToken);
            }

            return created;
        }
    }
}
