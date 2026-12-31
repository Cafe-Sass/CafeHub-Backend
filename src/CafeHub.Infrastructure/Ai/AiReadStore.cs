using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Dashboard;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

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

        public async Task<AiSalesSummarySnapshot> GetSalesSummaryAsync(
            AiSalesSummaryRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            const string bucketSql = """
                SELECT
                    to_char(timezone(@tz, COALESCE(responded_at, submitted_at)), @format) AS "Bucket",
                    COALESCE(SUM(total_amount), 0) AS "Sales",
                    COUNT(*)::integer AS "Orders"
                FROM orders
                WHERE status = 'Accepted'
                  AND COALESCE(responded_at, submitted_at) >= @from
                  AND COALESCE(responded_at, submitted_at) < @to
                  AND (@branch_id IS NULL OR branch_id = @branch_id)
                GROUP BY 1
                """;

            var bucketRows = await context.Database
                .SqlQueryRaw<SalesBucketRow>(
                    bucketSql,
                    new NpgsqlParameter("tz", NpgsqlDbType.Text) { Value = request.TimeZoneId },
                    new NpgsqlParameter("format", NpgsqlDbType.Text)
                    {
                        Value = string.Equals(request.GroupBy, "hour", StringComparison.OrdinalIgnoreCase)
                            ? "HH24"
                            : "YYYY-MM-DD",
                    },
                    new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = request.From },
                    new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = request.To },
                    new NpgsqlParameter("branch_id", NpgsqlDbType.Uuid)
                    {
                        Value = (object?)request.BranchId ?? DBNull.Value,
                    })
                .ToListAsync(cancellationToken);

            var payments = context.Payments.AsNoTracking()
                .Where(payment => payment.Status == PaymentStatus.Confirmed
                    && payment.ConfirmedAt >= request.From
                    && payment.ConfirmedAt < request.To);
            if (request.BranchId is { } branchId)
            {
                payments = payments.Where(payment => context.Bills.Any(
                    bill => bill.Id == payment.BillId && bill.BranchId == branchId));
            }

            var collected = await payments
                .SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m;
            var buckets = bucketRows
                .Select(row => new AiSalesBucket(row.Bucket, row.Sales, row.Orders))
                .ToArray();
            return new AiSalesSummarySnapshot(buckets, collected);
        }

        public async Task<OffsetPage<AiSalesItem>> ListSalesItemsAsync(
            AiSalesItemsRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var rows = await context.Orders.AsNoTracking()
                .WhereAcceptedInRange(request.BranchId, request.From, request.To)
                .SelectMany(order => order.Items)
                .Where(item => item.ProductId != null)
                .GroupBy(item => new { item.ProductId, item.ProductName })
                .Select(group => new
                {
                    group.Key.ProductId,
                    group.Key.ProductName,
                    Quantity = group.Sum(item => item.Quantity),
                    Sales = group.Sum(item => item.LineTotal),
                })
                .OrderByDescending(row => row.Sales)
                .ThenBy(row => row.ProductName)
                .ThenBy(row => row.ProductId)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize + 1)
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(row => new AiSalesItem(
                    row.ProductId!.Value,
                    row.ProductName,
                    row.Quantity,
                    row.Sales))
                .ToArray();
            return OffsetPage<AiSalesItem>.Create(items, request.Page, request.PageSize, null);
        }

        public async Task<OffsetPage<AiPaymentExceptionItem>> ListPaymentExceptionsAsync(
            AiPaymentExceptionsRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            const string sql = """
                SELECT
                    exceptions.status AS "Status",
                    exceptions.id AS "Id",
                    exceptions.branch_id AS "BranchId",
                    exceptions.amount AS "Amount",
                    exceptions.occurred_at AS "OccurredAt"
                FROM (
                    SELECT
                        'OpenBill'::text AS status,
                        b.id AS id,
                        b.branch_id AS branch_id,
                        GREATEST(
                            COALESCE((
                                SELECT SUM(o.total_amount)
                                FROM orders o
                                WHERE o.bill_id = b.id AND o.status = 'Accepted'
                            ), 0) - COALESCE((
                                SELECT SUM(p.amount)
                                FROM payments p
                                WHERE p.bill_id = b.id AND p.status = 'Confirmed'
                            ), 0),
                            0::numeric
                        ) AS amount,
                        b.opened_at AS occurred_at
                    FROM bills b
                    WHERE b.status = 'Open'
                      AND b.opened_at >= @from
                      AND b.opened_at < @to
                      AND (@branch_id IS NULL OR b.branch_id = @branch_id)
                      AND (@status IS NULL OR @status = 'OpenBill')

                    UNION ALL

                    SELECT
                        CASE WHEN p.status = 'PendingReview' THEN 'PendingProof' ELSE 'RejectedProof' END AS status,
                        p.id AS id,
                        b.branch_id AS branch_id,
                        COALESCE(p.claimed_amount, p.amount) AS amount,
                        p.updated_at AS occurred_at
                    FROM payments p
                    INNER JOIN bills b ON b.id = p.bill_id
                    WHERE p.status IN ('PendingReview', 'Rejected')
                      AND p.updated_at >= @from
                      AND p.updated_at < @to
                      AND (@branch_id IS NULL OR b.branch_id = @branch_id)
                      AND (@status IS NULL
                          OR @status = CASE WHEN p.status = 'PendingReview' THEN 'PendingProof' ELSE 'RejectedProof' END)

                    UNION ALL

                    SELECT
                        'RejectedOrder'::text AS status,
                        o.id AS id,
                        o.branch_id AS branch_id,
                        o.total_amount AS amount,
                        COALESCE(o.responded_at, o.updated_at) AS occurred_at
                    FROM orders o
                    WHERE o.status = 'Rejected'
                      AND COALESCE(o.responded_at, o.updated_at) >= @from
                      AND COALESCE(o.responded_at, o.updated_at) < @to
                      AND (@branch_id IS NULL OR o.branch_id = @branch_id)
                      AND (@status IS NULL OR @status = 'RejectedOrder')
                ) AS exceptions
                ORDER BY exceptions.occurred_at DESC, exceptions.id ASC, exceptions.status ASC
                OFFSET @offset LIMIT @limit
                """;

            var rows = await context.Database
                .SqlQueryRaw<PaymentExceptionRow>(
                    sql,
                    new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = request.From },
                    new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = request.To },
                    new NpgsqlParameter("branch_id", NpgsqlDbType.Uuid)
                    {
                        Value = (object?)request.BranchId ?? DBNull.Value,
                    },
                    new NpgsqlParameter("status", NpgsqlDbType.Text)
                    {
                        Value = (object?)request.Status ?? DBNull.Value,
                    },
                    new NpgsqlParameter("offset", NpgsqlDbType.Bigint)
                    {
                        Value = (long)(request.Page - 1) * request.PageSize,
                    },
                    new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = request.PageSize + 1 })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(row => new AiPaymentExceptionItem(
                    row.Status,
                    row.Id,
                    row.BranchId,
                    row.Amount,
                    row.OccurredAt))
                .ToArray();
            return OffsetPage<AiPaymentExceptionItem>.Create(items, request.Page, request.PageSize, null);
        }

        public async Task<AiWifiSummary> GetWifiSummaryAsync(
            AiWifiSummaryRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var dineInOrders = context.Orders.AsNoTracking()
                .WhereAcceptedInRange(request.BranchId, request.From, request.To)
                .Where(order => order.ServiceType == OrderServiceType.DineIn);
            var eligibleOrders = await dineInOrders.CountAsync(cancellationToken);
            var wifiOrders = await dineInOrders
                .Where(order => order.Items.Any(item => item.WifiPackageId != null))
                .CountAsync(cancellationToken);

            var counts = await context.WifiVouchers.AsNoTracking()
                .GroupBy(voucher => voucher.Status)
                .Select(group => new { Status = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken);
            var available = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Available)?.Count ?? 0;
            var assigned = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Assigned)?.Count ?? 0;
            var voided = counts.FirstOrDefault(row => row.Status == WifiVoucherStatus.Void)?.Count ?? 0;
            return new AiWifiSummary(
                eligibleOrders,
                wifiOrders,
                new AiWifiTokenCounts(available, assigned, voided, available + assigned + voided),
                "CafeWide");
        }

        public async Task<OffsetPage<AiInventoryStockItem>> ListInventoryStockAsync(
            AiInventoryStockRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var stockBatches = context.InventoryBatches.AsNoTracking();
            if (request.BranchId is { } branchId)
            {
                stockBatches = stockBatches.Where(batch => batch.BranchId == branchId);
            }

            var levels = stockBatches
                .GroupBy(batch => new { batch.ItemId, batch.BranchId })
                .Select(group => new
                {
                    group.Key.ItemId,
                    group.Key.BranchId,
                    OnHand = group.Sum(batch => batch.RemainingQuantity),
                });

            var rows = await levels
                .OrderBy(row => row.ItemId)
                .ThenBy(row => row.BranchId)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize + 1)
                .ToListAsync(cancellationToken);
            if (rows.Count == 0)
            {
                return OffsetPage<AiInventoryStockItem>.Create([], request.Page, request.PageSize, null);
            }

            var itemIds = rows.Select(row => row.ItemId).Distinct().ToArray();
            var branchIds = rows.Select(row => row.BranchId).Distinct().ToArray();
            var items = await context.InventoryItems.AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .Select(item => new
                {
                    item.Id,
                    item.Name,
                    item.Unit,
                    item.LowStockThreshold,
                    item.TracksExpiry,
                    item.NearExpiryDays,
                })
                .ToDictionaryAsync(item => item.Id, cancellationToken);
            var batchRows = await context.InventoryBatches.AsNoTracking()
                .Where(batch => itemIds.Contains(batch.ItemId)
                    && branchIds.Contains(batch.BranchId)
                    && batch.RemainingQuantity > 0m
                    && batch.ExpiryDate != null)
                .OrderBy(batch => batch.ExpiryDate)
                .ThenBy(batch => batch.Id)
                .Select(batch => new
                {
                    batch.Id,
                    batch.ItemId,
                    batch.BranchId,
                    batch.RemainingQuantity,
                    batch.ExpiryDate,
                })
                .ToListAsync(cancellationToken);
            var batchesByKey = batchRows
                .GroupBy(batch => (batch.ItemId, batch.BranchId))
                .ToDictionary(group => group.Key, group => group.ToArray());

            var pageItems = new List<AiInventoryStockItem>(rows.Count);
            foreach (var row in rows)
            {
                if (!items.TryGetValue(row.ItemId, out var item))
                {
                    continue;
                }

                var itemBatches = batchesByKey.GetValueOrDefault((row.ItemId, row.BranchId)) ?? [];
                var detailed = itemBatches
                    .Select(batch =>
                    {
                        var expiry = batch.ExpiryDate!.Value;
                        return (
                            Entry: new AiInventoryBatch(
                                batch.Id,
                                batch.RemainingQuantity,
                                expiry,
                                expiry.DayNumber - request.Today.DayNumber),
                            Kind: InventoryAlertRule.ClassifyExpiry(
                                expiry,
                                request.Today,
                                item.NearExpiryDays));
                    })
                    .ToArray();

                pageItems.Add(new AiInventoryStockItem(
                    row.ItemId,
                    item.Name,
                    item.Unit.ToString(),
                    row.BranchId,
                    row.OnHand,
                    item.LowStockThreshold,
                    item.TracksExpiry,
                    item.NearExpiryDays,
                    detailed.Select(entry => entry.Entry).ToArray(),
                    detailed
                        .Where(entry => entry.Kind == InventoryAlertKind.Expired)
                        .Select(entry => entry.Entry)
                        .ToArray(),
                    detailed
                        .Where(entry => entry.Kind == InventoryAlertKind.NearExpiry)
                        .Select(entry => entry.Entry)
                        .ToArray()));
            }

            return OffsetPage<AiInventoryStockItem>.Create(pageItems, request.Page, request.PageSize, null);
        }

        public async Task<OffsetPage<AiInventoryMovement>> ListInventoryMovementsAsync(
            AiInventoryMovementsRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var query = context.StockMovements.AsNoTracking()
                .Where(movement => movement.CreatedAt >= request.From
                    && movement.CreatedAt < request.To);
            if (request.BranchId is { } branchId)
            {
                query = query.Where(movement => movement.BranchId == branchId);
            }

            var rows = await query
                .OrderByDescending(movement => movement.CreatedAt)
                .ThenByDescending(movement => movement.Id)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize + 1)
                .Select(movement => new
                {
                    movement.Id,
                    movement.ItemId,
                    ItemName = context.InventoryItems
                        .Where(item => item.Id == movement.ItemId)
                        .Select(item => item.Name)
                        .FirstOrDefault(),
                    movement.BranchId,
                    movement.BatchId,
                    movement.Type,
                    movement.Quantity,
                    movement.CreatedAt,
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(row => new AiInventoryMovement(
                    row.Id,
                    row.ItemId,
                    row.ItemName ?? string.Empty,
                    row.BranchId,
                    row.BatchId,
                    row.Type.ToString(),
                    row.Quantity,
                    row.CreatedAt))
                .ToArray();
            return OffsetPage<AiInventoryMovement>.Create(items, request.Page, request.PageSize, null);
        }

        public async Task<OffsetPage<AiStaffAttendanceItem>> ListStaffAttendanceAsync(
            AiStaffAttendanceRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var query = context.AttendanceRecords.AsNoTracking()
                .Where(record => record.CheckInAt < request.To
                    && (record.CheckOutAt == null || record.CheckOutAt >= request.From));
            if (request.BranchId is { } branchId)
            {
                query = query.Where(record => record.BranchId == branchId);
            }

            var rows = await query
                .OrderByDescending(record => record.CheckInAt)
                .ThenByDescending(record => record.Id)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize + 1)
                .Select(record => new
                {
                    record.Id,
                    record.StaffId,
                    record.BranchId,
                    record.CheckInAt,
                    record.CheckOutAt,
                    record.Source,
                })
                .ToListAsync(cancellationToken);
            if (rows.Count == 0)
            {
                return OffsetPage<AiStaffAttendanceItem>.Create([], request.Page, request.PageSize, null);
            }

            var staffIds = rows.Select(row => row.StaffId).Distinct().ToArray();
            var activeByStaff = await context.TenantUsers.AsNoTracking()
                .Where(user => staffIds.Contains(user.Id))
                .Select(user => new { user.Id, Active = user.DeletedAt == null })
                .ToDictionaryAsync(user => user.Id, user => user.Active, cancellationToken);
            var roleRows = await (
                    from link in context.TenantUserRoles
                    join role in context.TenantRoles on link.RoleId equals role.Id
                    where staffIds.Contains(link.TenantUserId) && role.DeletedAt == null
                    orderby role.Name
                    select new { link.TenantUserId, role.Name })
                .ToListAsync(cancellationToken);
            var rolesByStaff = roleRows
                .GroupBy(row => row.TenantUserId)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(row => row.Name).Distinct(StringComparer.Ordinal).ToArray());

            var items = rows
                .Select(row => new AiStaffAttendanceItem(
                    row.Id,
                    row.StaffId,
                    row.BranchId,
                    rolesByStaff.GetValueOrDefault(row.StaffId) ?? [],
                    activeByStaff.GetValueOrDefault(row.StaffId),
                    row.CheckOutAt is null,
                    row.CheckInAt,
                    row.CheckOutAt,
                    row.Source.ToString()))
                .ToArray();
            return OffsetPage<AiStaffAttendanceItem>.Create(items, request.Page, request.PageSize, null);
        }

        private static string ResolvePrinterStatus(PrinterStatus[]? statuses)
        {
            if (statuses is null || statuses.Length == 0)
            {
                return "NotConfigured";
            }

            return statuses.Contains(PrinterStatus.Active) ? "Active" : "Inactive";
        }

        private sealed record SalesBucketRow(string Bucket, decimal Sales, int Orders);

        private sealed record PaymentExceptionRow(
            string Status,
            Guid Id,
            Guid BranchId,
            decimal Amount,
            DateTimeOffset OccurredAt);
    }
}
