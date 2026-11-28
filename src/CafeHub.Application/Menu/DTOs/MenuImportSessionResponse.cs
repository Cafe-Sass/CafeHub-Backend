using CafeHub.Domain.Tenants;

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
        DateTimeOffset UpdatedAt)
    {
        public static MenuImportSessionResponse From(MenuImportSession session) => new(
            session.Id,
            session.Status.ToString(),
            session.FailureCode,
            session.CreatedBy,
            session.AppliedBy,
            session.AppliedAt,
            session.CreatedCategoryCount,
            session.CreatedProductCount,
            session.CreatedAt,
            session.UpdatedAt);
    }
}
