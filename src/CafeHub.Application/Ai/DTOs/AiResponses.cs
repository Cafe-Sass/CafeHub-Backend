using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Ai.DTOs
{
    public sealed record AiServiceKeyResponse(
        Guid Id,
        Guid TenantId,
        string Name,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? RevokedAt)
    {
        public static AiServiceKeyResponse From(AiServiceKey key) =>
            new(
                key.Id,
                key.TenantId,
                key.Name,
                key.Status.ToString(),
                key.CreatedAt,
                key.UpdatedAt,
                key.RevokedAt);
    }

    public sealed record AiServiceKeyCreatedResponse(
        Guid Id,
        Guid TenantId,
        string Name,
        string Status,
        string Key,
        DateTimeOffset CreatedAt);

    public sealed record AiBranchItem(
        Guid Id,
        string Name,
        string? OpeningHours,
        string Status,
        string PrinterStatus);

    public sealed record AiMenuItem(
        Guid Id,
        string Name,
        Guid CategoryId,
        string CategoryName,
        decimal? Price,
        string Currency,
        bool Active);

    public sealed record AiOrderLine(
        Guid? ProductId,
        string ProductName,
        int Quantity);

    public sealed record AiOrderItem(
        Guid Id,
        Guid BranchId,
        string Status,
        DateTimeOffset SubmittedAt,
        int MinutesWaiting,
        IReadOnlyList<AiOrderLine> Items);

    public sealed record AiSalesBucket(
        string Bucket,
        decimal Sales,
        int Orders);

    public sealed record AiSalesSummary(
        DateOnly From,
        DateOnly To,
        Guid? BranchId,
        string GroupBy,
        decimal Sales,
        decimal Collected,
        int Orders,
        IReadOnlyList<AiSalesBucket> Buckets);

    public sealed record AiSalesItem(
        Guid ProductId,
        string ProductName,
        int Quantity,
        decimal Sales);

    public sealed record AiPaymentExceptionItem(
        string Status,
        Guid Id,
        Guid BranchId,
        decimal Amount,
        DateTimeOffset OccurredAt);

    public sealed record AiWifiTokenCounts(
        int Available,
        int Assigned,
        int Void,
        int Total);

    public sealed record AiWifiSummary(
        int EligibleOrders,
        int WifiOrders,
        AiWifiTokenCounts Tokens,
        string TokenScope);

    public sealed record AiInventoryBatch(
        Guid BatchId,
        decimal RemainingQuantity,
        DateOnly ExpiryDate,
        int DaysToExpiry);

    public sealed record AiInventoryStockItem(
        Guid ItemId,
        string ItemName,
        string Unit,
        Guid BranchId,
        decimal OnHand,
        decimal ReorderLevel,
        bool TracksExpiry,
        int NearExpiryDays,
        IReadOnlyList<AiInventoryBatch> Batches,
        IReadOnlyList<AiInventoryBatch> ExpiredBatches,
        IReadOnlyList<AiInventoryBatch> ExpiringBatches);

    public sealed record AiInventoryMovement(
        Guid Id,
        Guid ItemId,
        string ItemName,
        Guid BranchId,
        Guid BatchId,
        string Type,
        decimal Quantity,
        DateTimeOffset CreatedAt);

    public sealed record AiStaffAttendanceItem(
        Guid Id,
        Guid StaffId,
        Guid BranchId,
        IReadOnlyList<string> Roles,
        bool Active,
        bool OnShift,
        DateTimeOffset CheckInAt,
        DateTimeOffset? CheckOutAt,
        string Source);

    public sealed record AiInsightIngestResponse(
        string RunId,
        int Received,
        int Created,
        int Updated,
        int SkippedDismissed,
        int Expired);
}
