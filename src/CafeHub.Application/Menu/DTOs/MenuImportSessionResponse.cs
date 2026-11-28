namespace CafeHub.Application.Menu.DTOs
{
    public sealed record MenuImportSessionResponse(
        Guid Id,
        string Status,
        string? FailureCode,
        Guid CreatedBy,
        Guid? AppliedBy,
        DateTimeOffset? AppliedAt,
        int CreatedCategoryCount,
        int CreatedProductCount,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);
}
