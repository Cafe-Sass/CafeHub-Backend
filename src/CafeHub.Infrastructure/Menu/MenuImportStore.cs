using System.Data;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Menu
{
    internal sealed class MenuImportStore(TenantDbContext context) : IMenuImportStore
    {
        public async Task<Result<MenuImportSessionResponse>> AddAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            context.MenuImportSessions.Add(session);
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success(ToResponse(session));
        }

        public async Task<OffsetPage<MenuImportSessionResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken)
        {
            var sessions = context.MenuImportSessions.AsNoTracking();
            await using var transaction = includeTotalCount
                ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken)
                : null;
            var totalCount = includeTotalCount ? await sessions.CountAsync(cancellationToken) : (int?)null;
            var rows = await sessions
                .OrderByDescending(session => session.CreatedAt)
                .ThenByDescending(session => session.Id)
                .Skip(checked((page - 1) * pageSize))
                .Take(checked(pageSize + 1))
                .ToListAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return OffsetPage<MenuImportSessionResponse>.Create(
                rows.Select(ToResponse).ToArray(), page, pageSize, totalCount);
        }

        public async Task<MenuImportSessionResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            var session = await context.MenuImportSessions.AsNoTracking()
                .SingleOrDefaultAsync(session => session.Id == id, cancellationToken);
            return session is null ? null : ToResponse(session);
        }

        public async Task<MenuImportSession?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            await context.MenuImportSessions
                .SingleOrDefaultAsync(session => session.Id == id, cancellationToken);

        public async Task<IReadOnlySet<string>> ListActiveProductNamesAsync(CancellationToken cancellationToken)
        {
            var names = await context.Products.AsNoTracking()
                .Where(product => product.Status == ProductStatus.Active)
                .Select(product => product.Name)
                .ToListAsync(cancellationToken);
            return names.Select(name => name.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        }

        public Task<Result<MenuImportSessionResponse>> SaveAsync(
            MenuImportSession session, CancellationToken cancellationToken) =>
            SaveChangesAsync(session, cancellationToken);

        public async Task<Result<MenuImportSessionResponse>> ReplaceDraftsAsync(
            MenuImportSession session, IReadOnlyList<MenuImportDraftItem> drafts, CancellationToken cancellationToken)
        {
            var existing = await context.MenuImportDraftItems
                .Where(item => item.SessionId == session.Id)
                .ToListAsync(cancellationToken);
            context.MenuImportDraftItems.RemoveRange(existing);
            context.MenuImportDraftItems.AddRange(drafts);
            return await SaveChangesAsync(session, cancellationToken);
        }

        public async Task<IReadOnlyList<MenuImportDraftItem>> ListDraftItemsAsync(
            Guid sessionId, CancellationToken cancellationToken) =>
            await context.MenuImportDraftItems.AsNoTracking()
                .Where(item => item.SessionId == sessionId && item.Status == MenuImportDraftItemStatus.Active)
                .OrderBy(item => item.CreatedAt)
                .ThenBy(item => item.Id)
                .ToListAsync(cancellationToken);

        public Task<MenuImportDraftItem?> FindDraftItemAsync(
            Guid sessionId, Guid itemId, CancellationToken cancellationToken) =>
            context.MenuImportDraftItems.SingleOrDefaultAsync(
                item => item.SessionId == sessionId && item.Id == itemId, cancellationToken);

        public async Task<Result<MenuImportDraftItemResponse>> SaveDraftItemAsync(
            MenuImportDraftItem item, CancellationToken cancellationToken)
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success(MenuImportDraftItemResponse.From(item));
        }

        public async Task<Result> RemoveDraftItemAsync(
            MenuImportDraftItem item, CancellationToken cancellationToken)
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        private async Task<Result<MenuImportSessionResponse>> SaveChangesAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.ConcurrencyConflict());
            }

            return Result.Success(ToResponse(session));
        }

        private static MenuImportSessionResponse ToResponse(MenuImportSession session) => new(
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
