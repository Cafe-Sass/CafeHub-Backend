using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Promotions
{
    internal sealed class FakePromoBannerStore : IPromoBannerStore
    {
        public List<PromoBanner> Created { get; } = new();

        public List<UpdateCall> Updated { get; } = new();

        public List<ReorderCall> Reordered { get; } = new();

        public List<StatusCall> StatusChanges { get; } = new();

        public List<ListCall> Listed { get; } = new();

        public List<Guid> Gotten { get; } = new();

        public List<PromoBannerResponse> Banners { get; } = new();

        public int ActiveCount { get; set; }

        public Error? Failure { get; set; }

        public Task<OffsetPage<PromoBannerResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken)
        {
            Listed.Add(new ListCall(page, pageSize, includeTotalCount));
            return Task.FromResult(OffsetPage<PromoBannerResponse>.Create(Banners, page, pageSize, null));
        }

        public Task<PromoBannerResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            Gotten.Add(id);
            return Task.FromResult(Banners.SingleOrDefault(banner => banner.Id == id));
        }

        public Task<Result<PromoBannerResponse>> CreateAsync(
            PromoBanner banner, CancellationToken cancellationToken)
        {
            Created.Add(banner);
            return Task.FromResult(Failure is null
                ? Result.Success(Response(banner))
                : Result.Failure<PromoBannerResponse>(Failure));
        }

        public Task<int> CountActiveAsync(CancellationToken cancellationToken) => Task.FromResult(ActiveCount);

        public Task<Result<PromoBannerResponse>> UpdateAsync(
            Guid id,
            string title,
            string text,
            DateTimeOffset? startsAt,
            DateTimeOffset? endsAt,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken)
        {
            Updated.Add(new UpdateCall(id, title, text, startsAt, endsAt, concurrencyToken, actorUserId));
            return Task.FromResult(Failure is null
                ? Result.Success(Banners.FirstOrDefault(banner => banner.Id == id) ?? Banner(id))
                : Result.Failure<PromoBannerResponse>(Failure));
        }

        public Task<Result<IReadOnlyList<PromoBannerResponse>>> ReorderAsync(
            IReadOnlyList<Guid> orderedIds, Guid actorUserId, CancellationToken cancellationToken)
        {
            Reordered.Add(new ReorderCall(orderedIds, actorUserId));
            return Task.FromResult(Failure is null
                ? Result.Success<IReadOnlyList<PromoBannerResponse>>(Banners)
                : Result.Failure<IReadOnlyList<PromoBannerResponse>>(Failure));
        }

        public Task<Result<PromoBannerResponse>> ChangeStatusAsync(
            Guid id,
            PromoBannerStatus status,
            string concurrencyToken,
            Guid actorUserId,
            CancellationToken cancellationToken)
        {
            StatusChanges.Add(new StatusCall(id, status, concurrencyToken, actorUserId));
            return Task.FromResult(Failure is null
                ? Result.Success(Banners.FirstOrDefault(banner => banner.Id == id) ?? Banner(id))
                : Result.Failure<PromoBannerResponse>(Failure));
        }

        public static PromoBannerResponse Banner(Guid? id = null) => new(
            id ?? Guid.NewGuid(),
            "Offer",
            "Half price",
            "tenants/a/image",
            null,
            null,
            0,
            "Active",
            "1");

        private static PromoBannerResponse Response(PromoBanner banner) =>
            PromoBannerResponse.From(banner, 1);
    }

    internal sealed record UpdateCall(
        Guid Id,
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        string ConcurrencyToken,
        Guid ActorId);

    internal sealed record ReorderCall(IReadOnlyList<Guid> OrderedIds, Guid ActorId);

    internal sealed record StatusCall(Guid Id, PromoBannerStatus Status, string ConcurrencyToken, Guid ActorId);

    internal sealed record ListCall(int Page, int PageSize, bool IncludeTotalCount);
}
