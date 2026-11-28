using System.Globalization;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Audit;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Promotions
{
    internal sealed class PromoBannerStore(
        TenantDbContext context,
        ITenantAuditWriter auditWriter,
        TimeProvider timeProvider) : IPromoBannerStore, IGuestPromoStore
    {
        private const string TargetType = "promo_banners";

        public async Task<OffsetPage<PromoBannerResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken)
        {
            var banners = context.PromoBanners.AsNoTracking();
            var totalCount = includeTotalCount ? await banners.CountAsync(cancellationToken) : (int?)null;
            var rows = await banners
                .OrderBy(banner => banner.SortOrder)
                .ThenBy(banner => banner.Id)
                .Skip(checked((page - 1) * pageSize))
                .Take(checked(pageSize + 1))
                .Select(banner => new { Banner = banner, Version = EF.Property<uint>(banner, "xmin") })
                .ToListAsync(cancellationToken);

            return OffsetPage<PromoBannerResponse>.Create(
                rows.Select(row => PromoBannerResponse.From(row.Banner, row.Version)).ToArray(),
                page,
                pageSize,
                totalCount);
        }

        public async Task<PromoBannerResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            var row = await context.PromoBanners.AsNoTracking()
                .Where(banner => banner.Id == id)
                .Select(banner => new { Banner = banner, Version = EF.Property<uint>(banner, "xmin") })
                .SingleOrDefaultAsync(cancellationToken);
            return row is null ? null : PromoBannerResponse.From(row.Banner, row.Version);
        }

        public async Task<Result<PromoBannerResponse>> CreateAsync(
            PromoBanner banner, CancellationToken cancellationToken)
        {
            await context.LockPromoBannersAsync(cancellationToken);
            if (await CountActiveAsync(cancellationToken) >= PromoBanner.MaximumActiveBanners)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.LimitReached());
            }

            context.PromoBanners.Add(banner);
            var audit = await auditWriter.WriteAsync(new TenantAuditEntry
            {
                Action = "promotions.banners.created.succeeded",
                TargetType = TargetType,
                TargetId = banner.Id,
                ActorUserId = banner.CreatedBy,
                Changes = PromoBannerAuditChanges.Created(banner),
            }, cancellationToken);
            if (audit.IsFailure)
            {
                return Result.Failure<PromoBannerResponse>(audit.Error!);
            }

            await context.SaveChangesAsync(cancellationToken);
            return Result.Success(ToResponse(banner));
        }

        public async Task<Result<PromoBannerResponse>> UpdateAsync(
            Guid id,
            string title,
            string text,
            DateTimeOffset? startsAt,
            DateTimeOffset? endsAt,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken)
        {
            var banner = await context.PromoBanners
                .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
            if (banner is null)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.NotFound());
            }

            if (!TryParseVersion(concurrencyToken, out var version))
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.InvalidConcurrencyToken());
            }

            if (GetVersion(banner) != version)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.ConcurrencyConflict());
            }

            var before = PromoBannerAuditValues.From(banner);
            if (!banner.Update(title, text, startsAt, endsAt, timeProvider.GetUtcNow(), actorUserId))
            {
                return Result.Success(ToResponse(banner, version));
            }

            context.Entry(banner).Property<uint>("xmin").OriginalValue = version;
            var audit = await auditWriter.WriteAsync(new TenantAuditEntry
            {
                Action = "promotions.banners.updated.succeeded",
                TargetType = TargetType,
                TargetId = banner.Id,
                ActorUserId = actorUserId,
                Changes = PromoBannerAuditChanges.Updated(before, banner),
            }, cancellationToken);
            if (audit.IsFailure)
            {
                return Result.Failure<PromoBannerResponse>(audit.Error!);
            }

            return await SaveAsync(banner, cancellationToken);
        }

        public async Task<Result<PromoBannerResponse>> ChangeStatusAsync(
            Guid id,
            PromoBannerStatus status,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken)
        {
            await context.LockPromoBannersAsync(cancellationToken);
            var banner = await context.PromoBanners
                .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
            if (banner is null)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.NotFound());
            }

            if (!TryParseVersion(concurrencyToken, out var version))
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.InvalidConcurrencyToken());
            }

            if (GetVersion(banner) != version)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.ConcurrencyConflict());
            }

            if (banner.Status == status)
            {
                return Result.Success(ToResponse(banner, version));
            }

            if (status == PromoBannerStatus.Active
                && await CountActiveAsync(cancellationToken) >= PromoBanner.MaximumActiveBanners)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.LimitReached());
            }

            var before = banner.Status;
            banner.ChangeStatus(status, timeProvider.GetUtcNow(), actorUserId);
            context.Entry(banner).Property<uint>("xmin").OriginalValue = version;
            var audit = await auditWriter.WriteAsync(new TenantAuditEntry
            {
                Action = status == PromoBannerStatus.Active
                    ? "promotions.banners.reactivated.succeeded"
                    : "promotions.banners.deactivated.succeeded",
                TargetType = TargetType,
                TargetId = banner.Id,
                ActorUserId = actorUserId,
                Changes = PromoBannerAuditChanges.StatusChanged(before, banner),
            }, cancellationToken);
            if (audit.IsFailure)
            {
                return Result.Failure<PromoBannerResponse>(audit.Error!);
            }

            return await SaveAsync(banner, cancellationToken);
        }

        public async Task<Result<IReadOnlyList<PromoBannerResponse>>> ReorderAsync(
            IReadOnlyList<Guid> orderedIds, Guid actorUserId, CancellationToken cancellationToken)
        {
            await context.LockPromoBannersAsync(cancellationToken);
            var banners = await context.PromoBanners.ToListAsync(cancellationToken);
            var byId = banners.ToDictionary(banner => banner.Id);
            if (orderedIds.Count != banners.Count
                || orderedIds.Distinct().Count() != orderedIds.Count
                || orderedIds.Any(id => !byId.ContainsKey(id)))
            {
                return Result.Failure<IReadOnlyList<PromoBannerResponse>>(PromotionsErrors.InvalidOrder());
            }

            var now = timeProvider.GetUtcNow();
            var responses = new List<PromoBannerResponse>(banners.Count);
            for (var index = 0; index < orderedIds.Count; index++)
            {
                var banner = byId[orderedIds[index]];
                var previousOrder = banner.SortOrder;
                if (banner.SetSortOrder(index, now, actorUserId))
                {
                    var audit = await auditWriter.WriteAsync(new TenantAuditEntry
                    {
                        Action = "promotions.banners.reordered.succeeded",
                        TargetType = TargetType,
                        TargetId = banner.Id,
                        ActorUserId = actorUserId,
                        Changes = PromoBannerAuditChanges.Reordered(previousOrder, banner),
                    }, cancellationToken);
                    if (audit.IsFailure)
                    {
                        return Result.Failure<IReadOnlyList<PromoBannerResponse>>(audit.Error!);
                    }
                }

                responses.Add(ToResponse(banner));
            }

            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Failure<IReadOnlyList<PromoBannerResponse>>(PromotionsErrors.ConcurrencyConflict());
            }

            return Result.Success<IReadOnlyList<PromoBannerResponse>>(responses);
        }

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
            context.PromoBanners.CountAsync(banner => banner.Status == PromoBannerStatus.Active, cancellationToken);

        public async Task<IReadOnlyList<PromoBanner>?> ListByQrCodeAsync(
            string qrCode, CancellationToken cancellationToken)
        {
            var qrResolves = await context.BranchTables.AsNoTracking()
                .Join(
                    context.Branches,
                    table => table.BranchId,
                    branch => branch.Id,
                    (table, branch) => new { table, branch })
                .AnyAsync(
                    joined => joined.table.QrCode == qrCode
                        && joined.table.Status == BranchTableStatus.Active
                        && joined.branch.LifecycleStatus == BranchLifecycleStatus.Active,
                    cancellationToken);
            if (!qrResolves)
            {
                return null;
            }

            return await context.PromoBanners.AsNoTracking().ToListAsync(cancellationToken);
        }

        public Task<bool> IsPublicImageKeyAsync(
            string mediaKey, DateTimeOffset now, CancellationToken cancellationToken) =>
            context.PromoBanners.AsNoTracking().AnyAsync(
                banner => banner.ImageMediaKey == mediaKey
                    && banner.Status == PromoBannerStatus.Active
                    && (banner.StartsAt == null || banner.StartsAt <= now)
                    && (banner.EndsAt == null || banner.EndsAt > now),
                cancellationToken);

        private async Task<Result<PromoBannerResponse>> SaveAsync(
            PromoBanner banner, CancellationToken cancellationToken)
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Failure<PromoBannerResponse>(PromotionsErrors.ConcurrencyConflict());
            }

            return Result.Success(ToResponse(banner));
        }

        private PromoBannerResponse ToResponse(PromoBanner banner) => ToResponse(banner, GetVersion(banner));

        private static PromoBannerResponse ToResponse(PromoBanner banner, uint version) =>
            PromoBannerResponse.From(banner, version);

        private uint GetVersion(PromoBanner banner) =>
            context.Entry(banner).Property<uint>("xmin").CurrentValue;

        private static bool TryParseVersion(string value, out uint version) =>
            uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out version);
    }
}
