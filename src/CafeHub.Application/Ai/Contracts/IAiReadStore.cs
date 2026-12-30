using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Ai.Contracts
{
    public sealed record AiOrderListRequest(
        Guid? BranchId,
        OrderStatus? Status,
        DateTimeOffset? From,
        DateTimeOffset? To,
        int Page,
        int PageSize);

    public interface IAiReadStore
    {
        Task<IReadOnlyList<AiBranchItem>> ListBranchesAsync(CancellationToken cancellationToken);

        Task<OffsetPage<AiOrderItem>> ListOrdersAsync(
            AiOrderListRequest request,
            CancellationToken cancellationToken);

        Task<IReadOnlyList<AiMenuItem>> ListMenuItemsAsync(CancellationToken cancellationToken);
    }
}
