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
}
