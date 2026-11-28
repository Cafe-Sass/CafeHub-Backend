using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Menu.Commands
{
    internal sealed class FakeMenuImportStore : IMenuImportStore
    {
        public List<MenuImportSession> Added { get; } = new();

        public List<ListImportCall> Listed { get; } = new();

        public List<Guid> Gotten { get; } = new();

        public MenuImportSessionResponse? Response { get; set; }

        public Error? Failure { get; set; }

        public Task<Result<MenuImportSessionResponse>> AddAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            Added.Add(session);
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public Task<OffsetPage<MenuImportSessionResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken)
        {
            Listed.Add(new ListImportCall(page, pageSize, includeTotalCount));
            return Task.FromResult(OffsetPage<MenuImportSessionResponse>.Create([], page, pageSize, null));
        }

        public Task<MenuImportSessionResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            Gotten.Add(id);
            return Task.FromResult(Failure is null ? Response : null);
        }

        public static MenuImportSessionResponse ToResponse(MenuImportSession session) => new(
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

    internal sealed record ListImportCall(int Page, int PageSize, bool IncludeTotalCount);
}
