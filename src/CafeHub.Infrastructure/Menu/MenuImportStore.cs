using System.Data;
using CafeHub.Application.Abstractions.Results;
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
