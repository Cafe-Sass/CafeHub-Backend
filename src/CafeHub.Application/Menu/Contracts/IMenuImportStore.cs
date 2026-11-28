using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Contracts
{
    public interface IMenuImportStore
    {
        Task<Result<MenuImportSessionResponse>> AddAsync(
            MenuImportSession session, CancellationToken cancellationToken);

        Task<OffsetPage<MenuImportSessionResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken);

        Task<MenuImportSessionResponse?> GetAsync(Guid id, CancellationToken cancellationToken);

        Task<MenuImportSession?> FindAsync(Guid id, CancellationToken cancellationToken);

        Task<IReadOnlySet<string>> ListActiveProductNamesAsync(CancellationToken cancellationToken);

        Task<Result<MenuImportSessionResponse>> SaveAsync(
            MenuImportSession session, CancellationToken cancellationToken);

        Task<Result<MenuImportSessionResponse>> ReplaceDraftsAsync(
            MenuImportSession session, IReadOnlyList<MenuImportDraftItem> drafts, CancellationToken cancellationToken);

        Task<IReadOnlyList<MenuImportDraftItem>> ListDraftItemsAsync(
            Guid sessionId, CancellationToken cancellationToken);

        Task<MenuImportDraftItem?> FindDraftItemAsync(
            Guid sessionId, Guid itemId, CancellationToken cancellationToken);

        Task<Result<MenuImportDraftItemResponse>> SaveDraftItemAsync(
            MenuImportDraftItem item, CancellationToken cancellationToken);

        Task<Result> RemoveDraftItemAsync(MenuImportDraftItem item, CancellationToken cancellationToken);

        Task<IReadOnlyList<MenuImportCategoryLookup>> ListActiveCategoriesAsync(CancellationToken cancellationToken);

        Task<Result<MenuImportSessionResponse>> SaveAppliedAsync(
            MenuImportSession session, Guid actorId, CancellationToken cancellationToken);
    }
}
