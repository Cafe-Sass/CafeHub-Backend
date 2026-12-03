using System.Data;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Audit;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Audit;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Menu
{
    internal sealed class MenuImportStore(TenantDbContext context, ITenantAuditWriter auditWriter) : IMenuImportStore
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
            var ownsTransaction = includeTotalCount && context.Database.CurrentTransaction is null;
            await using var transaction = ownsTransaction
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

        public async Task<IReadOnlyList<MenuImportCategoryLookup>> ListActiveCategoriesAsync(
            CancellationToken cancellationToken)
        {
            var rows = await context.MenuCategories.AsNoTracking()
                .Where(category => category.Status == MenuCategoryStatus.Active)
                .Select(category => new { category.Id, category.ParentId, category.Name })
                .ToListAsync(cancellationToken);
            var activeRootIds = rows.Where(row => row.ParentId is null).Select(row => row.Id).ToHashSet();
            return rows
                .Where(row => row.ParentId is null || activeRootIds.Contains(row.ParentId.Value))
                .Select(row => new MenuImportCategoryLookup(row.Id, row.ParentId, row.Name))
                .ToArray();
        }

        public async Task<Result<MenuImportSessionResponse>> SaveAppliedAsync(
            MenuImportSession session, Guid actorId, CancellationToken cancellationToken)
        {
            var audit = await auditWriter.WriteAsync(new TenantAuditEntry
            {
                Action = "menu_imports.applied.succeeded",
                TargetType = "menu_import_sessions",
                TargetId = session.Id,
                ActorUserId = actorId,
                Changes = MenuImportAuditChanges.Applied(session),
            }, cancellationToken);
            if (audit.IsFailure)
            {
                return Result.Failure<MenuImportSessionResponse>(audit.Error!);
            }

            return await SaveChangesAsync(session, cancellationToken);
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

        private static MenuImportSessionResponse ToResponse(MenuImportSession session) =>
            MenuImportSessionResponse.From(session);
    }
}
