using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.Ai
{
    internal sealed class AiReadStore(TenantDbContext context, TimeProvider timeProvider) : IAiReadStore
    {
        public async Task<IReadOnlyList<AiBranchItem>> ListBranchesAsync(CancellationToken cancellationToken)
        {
            var branches = await context.Branches.AsNoTracking()
                .OrderBy(branch => branch.Name)
                .ThenBy(branch => branch.Id)
                .Select(branch => new
                {
                    branch.Id,
                    branch.Name,
                    branch.OpeningHoursSummary,
                    branch.LifecycleStatus,
                })
                .ToListAsync(cancellationToken);

            var printerStatuses = await context.Printers.AsNoTracking()
                .Select(printer => new { printer.BranchId, printer.Status })
                .ToListAsync(cancellationToken);
            var statusesByBranch = printerStatuses
                .GroupBy(printer => printer.BranchId)
                .ToDictionary(group => group.Key, group => group.Select(printer => printer.Status).ToArray());

            return branches
                .Select(branch => new AiBranchItem(
                    branch.Id,
                    branch.Name,
                    branch.OpeningHoursSummary,
                    branch.LifecycleStatus.ToString(),
                    ResolvePrinterStatus(statusesByBranch.GetValueOrDefault(branch.Id))))
                .ToArray();
        }

        public async Task<OffsetPage<AiOrderItem>> ListOrdersAsync(
            AiOrderListRequest request,
            CancellationToken cancellationToken)
        {
            var now = timeProvider.GetUtcNow();
            var orders = context.Orders.AsNoTracking();

            if (request.BranchId is { } branchId)
            {
                orders = orders.Where(order => order.BranchId == branchId);
            }

            if (request.Status is { } status)
            {
                orders = orders.Where(order => order.Status == status);
            }
            else if (request.From is null && request.To is null)
            {
                orders = orders.Where(order => order.Status == OrderStatus.Pending);
            }

            if (request.From is { } from && request.To is { } to)
            {
                orders = orders.Where(order => order.SubmittedAt >= from && order.SubmittedAt < to);
            }

            var rows = await orders
                .OrderByDescending(order => order.SubmittedAt)
                .ThenByDescending(order => order.Id)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize + 1)
                .Select(order => new
                {
                    order.Id,
                    order.BranchId,
                    order.Status,
                    order.SubmittedAt,
                    order.RespondedAt,
                    order.UpdatedAt,
                    Items = order.Items
                        .OrderBy(item => item.LineNumber)
                        .Select(item => new { item.ProductId, item.ProductName, item.Quantity })
                        .ToList(),
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(order =>
                {
                    var waitingEnd = order.Status == OrderStatus.Pending
                        ? now
                        : order.RespondedAt ?? order.UpdatedAt;
                    return new AiOrderItem(
                        order.Id,
                        order.BranchId,
                        order.Status.ToString(),
                        order.SubmittedAt,
                        Math.Max(0, (int)Math.Floor((waitingEnd - order.SubmittedAt).TotalMinutes)),
                        order.Items
                            .Select(item => new AiOrderLine(item.ProductId, item.ProductName, item.Quantity))
                            .ToArray());
                })
                .ToArray();

            return OffsetPage<AiOrderItem>.Create(items, request.Page, request.PageSize, null);
        }

        public async Task<IReadOnlyList<AiMenuItem>> ListMenuItemsAsync(CancellationToken cancellationToken)
        {
            var currency = await context.CafeSettings.AsNoTracking()
                .Select(settings => settings.CurrencyCode)
                .FirstOrDefaultAsync(cancellationToken)
                ?? CafeSettings.DefaultCurrencyCode;

            var items = await context.Products.AsNoTracking()
                .OrderBy(product => product.SortOrder)
                .ThenBy(product => product.Name)
                .ThenBy(product => product.Id)
                .Select(product => new
                {
                    product.Id,
                    product.Name,
                    product.CategoryId,
                    CategoryName = context.MenuCategories
                        .Where(category => category.Id == product.CategoryId)
                        .Select(category => category.Name)
                        .FirstOrDefault(),
                    Price = product.Sizes
                        .Where(size => size.IsDefault && size.Status == ProductComponentStatus.Active)
                        .Select(size => (decimal?)size.Price)
                        .FirstOrDefault(),
                    Active = product.Status == ProductStatus.Active,
                })
                .ToListAsync(cancellationToken);

            return items
                .Select(item => new AiMenuItem(
                    item.Id,
                    item.Name,
                    item.CategoryId,
                    item.CategoryName ?? string.Empty,
                    item.Price,
                    currency,
                    item.Active))
                .ToArray();
        }

        private static string ResolvePrinterStatus(PrinterStatus[]? statuses)
        {
            if (statuses is null || statuses.Length == 0)
            {
                return "NotConfigured";
            }

            return statuses.Contains(PrinterStatus.Active) ? "Active" : "Inactive";
        }
    }
}
