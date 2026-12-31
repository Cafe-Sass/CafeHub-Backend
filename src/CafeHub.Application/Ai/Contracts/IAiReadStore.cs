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

    public sealed record AiSalesSummaryRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To,
        string GroupBy,
        string TimeZoneId);

    public sealed record AiSalesSummarySnapshot(
        IReadOnlyList<AiSalesBucket> Buckets,
        decimal Collected);

    public sealed record AiSalesItemsRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To,
        int Page,
        int PageSize);

    public sealed record AiPaymentExceptionsRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To,
        string? Status,
        int Page,
        int PageSize);

    public sealed record AiWifiSummaryRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To);

    public sealed record AiInventoryStockRequest(
        Guid? BranchId,
        DateOnly Today,
        int Page,
        int PageSize);

    public sealed record AiInventoryMovementsRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To,
        int Page,
        int PageSize);

    public sealed record AiStaffAttendanceRequest(
        Guid? BranchId,
        DateTimeOffset From,
        DateTimeOffset To,
        int Page,
        int PageSize);

    public interface IAiReadStore
    {
        Task<IReadOnlyList<AiBranchItem>> ListBranchesAsync(CancellationToken cancellationToken);

        Task<OffsetPage<AiOrderItem>> ListOrdersAsync(
            AiOrderListRequest request,
            CancellationToken cancellationToken);

        Task<IReadOnlyList<AiMenuItem>> ListMenuItemsAsync(CancellationToken cancellationToken);

        Task<AiSalesSummarySnapshot> GetSalesSummaryAsync(
            AiSalesSummaryRequest request,
            CancellationToken cancellationToken);

        Task<OffsetPage<AiSalesItem>> ListSalesItemsAsync(
            AiSalesItemsRequest request,
            CancellationToken cancellationToken);

        Task<OffsetPage<AiPaymentExceptionItem>> ListPaymentExceptionsAsync(
            AiPaymentExceptionsRequest request,
            CancellationToken cancellationToken);

        Task<AiWifiSummary> GetWifiSummaryAsync(
            AiWifiSummaryRequest request,
            CancellationToken cancellationToken);

        Task<OffsetPage<AiInventoryStockItem>> ListInventoryStockAsync(
            AiInventoryStockRequest request,
            CancellationToken cancellationToken);

        Task<OffsetPage<AiInventoryMovement>> ListInventoryMovementsAsync(
            AiInventoryMovementsRequest request,
            CancellationToken cancellationToken);

        Task<OffsetPage<AiStaffAttendanceItem>> ListStaffAttendanceAsync(
            AiStaffAttendanceRequest request,
            CancellationToken cancellationToken);
    }
}
