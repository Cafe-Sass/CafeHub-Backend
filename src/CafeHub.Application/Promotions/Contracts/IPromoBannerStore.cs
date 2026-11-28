using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.Contracts
{
    public interface IPromoBannerStore
    {
        Task<OffsetPage<PromoBannerResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken);

        Task<PromoBannerResponse?> GetAsync(Guid id, CancellationToken cancellationToken);

        Task<Result<PromoBannerResponse>> CreateAsync(
            PromoBanner banner, CancellationToken cancellationToken);

        Task<int> CountActiveAsync(CancellationToken cancellationToken);

        Task<Result<PromoBannerResponse>> UpdateAsync(
            Guid id,
            string title,
            string text,
            DateTimeOffset? startsAt,
            DateTimeOffset? endsAt,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken);

        Task<Result<IReadOnlyList<PromoBannerResponse>>> ReorderAsync(
            IReadOnlyList<Guid> orderedIds, Guid actorUserId, CancellationToken cancellationToken);

        Task<Result<PromoBannerResponse>> ChangeStatusAsync(
            Guid id,
            PromoBannerStatus status,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken);
    }
}
