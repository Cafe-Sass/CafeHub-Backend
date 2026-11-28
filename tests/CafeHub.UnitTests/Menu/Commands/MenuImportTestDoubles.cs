using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Menu.Commands
{
    internal sealed class FakeMenuImportStore : IMenuImportStore
    {
        private readonly Dictionary<Guid, List<MenuImportDraftItem>> draftsBySession = new();

        public List<MenuImportSession> Added { get; } = new();

        public List<ListImportCall> Listed { get; } = new();

        public List<Guid> Gotten { get; } = new();

        public List<Guid> Found { get; } = new();

        public HashSet<string> ActiveProductNames { get; } = new(StringComparer.Ordinal);

        public List<MenuImportSession> Saved { get; } = new();

        public List<ReplaceDraftsCall> Replaced { get; } = new();

        public MenuImportSession? Session { get; set; }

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

        public Task<MenuImportSession?> FindAsync(Guid id, CancellationToken cancellationToken)
        {
            Found.Add(id);
            return Task.FromResult(Session);
        }

        public Task<IReadOnlySet<string>> ListActiveProductNamesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(ActiveProductNames);

        public Task<Result<MenuImportSessionResponse>> SaveAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            Saved.Add(session);
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public Task<Result<MenuImportSessionResponse>> ReplaceDraftsAsync(
            MenuImportSession session, IReadOnlyList<MenuImportDraftItem> drafts, CancellationToken cancellationToken)
        {
            Replaced.Add(new ReplaceDraftsCall(session.Id, drafts));
            draftsBySession[session.Id] = drafts.ToList();
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public void SeedDrafts(Guid sessionId, params MenuImportDraftItem[] drafts) =>
            draftsBySession[sessionId] = drafts.ToList();

        public IReadOnlyList<MenuImportDraftItem> DraftsFor(Guid sessionId) =>
            draftsBySession.TryGetValue(sessionId, out var drafts) ? drafts : [];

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

    internal sealed record ReplaceDraftsCall(Guid SessionId, IReadOnlyList<MenuImportDraftItem> Drafts);

    internal sealed class FakeMenuExtractionProvider : IMenuExtractionProvider
    {
        public Result<MenuExtractionResult> Extraction { get; set; } =
            Result.Success(new MenuExtractionResult([]));

        public List<string> MediaKeys { get; } = new();

        public Task<Result<MenuExtractionResult>> ExtractAsync(
            string mediaKey, CancellationToken cancellationToken)
        {
            MediaKeys.Add(mediaKey);
            return Task.FromResult(Extraction);
        }
    }
}
