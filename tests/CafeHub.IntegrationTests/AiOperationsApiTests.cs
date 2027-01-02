using System.Net;
using System.Text.Json;
using CafeHub.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using static CafeHub.IntegrationTests.CriticalFlowScenario;

namespace CafeHub.IntegrationTests
{
    public sealed partial class AiReadApiTests
    {
        private static readonly string[] RolePermissions = ["inventory.view"];

        [Fact]
        public async Task AiInventoryStockAndMovementsSeparateExpiredFromExpiringAndChangeNoRows()
        {
            var tenant = fixture.Tenants[0];
            var label = "AiInv" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var owner = await CriticalFlowScenario.LoginAsync(fixture, tenant);
            await SetCafeTimezoneAsync(tenant.Slug, "Africa/Cairo");
            try
            {
                var todayCairo = CairoToday();
                using var itemResponse = await flow.PostAsync(
                    "/inventory",
                    new
                    {
                        name = $"AI Stock {label}",
                        unit = "Kg",
                        lowStockThreshold = 2m,
                        tracksExpiry = true,
                        nearExpiryDays = 5,
                    });
                var item = await ReadAsync<AiInventoryItemDto>(itemResponse, HttpStatusCode.Created);

                var expiredBatch = await ReceiveBatchAsync(
                    owner,
                    tenant.Slug,
                    flow.BranchId,
                    item.Id,
                    quantity: 4m,
                    receivedDate: todayCairo.AddDays(-10),
                    expiryDate: todayCairo.AddDays(-1),
                    label);
                var expiringBatch = await ReceiveBatchAsync(
                    owner,
                    tenant.Slug,
                    flow.BranchId,
                    item.Id,
                    quantity: 3m,
                    receivedDate: todayCairo.AddDays(-10),
                    expiryDate: todayCairo.AddDays(5),
                    label);
                var laterBatch = await ReceiveBatchAsync(
                    owner,
                    tenant.Slug,
                    flow.BranchId,
                    item.Id,
                    quantity: 2m,
                    receivedDate: todayCairo.AddDays(-10),
                    expiryDate: todayCairo.AddDays(6),
                    label);

                using var consume = await SendOwnerAsync(
                    owner,
                    tenant.Slug,
                    HttpMethod.Post,
                    $"/branches/{flow.BranchId}/inventory/movements",
                    new
                    {
                        itemId = item.Id,
                        batchId = (Guid?)null,
                        type = "Consume",
                        quantity = 2m,
                        reason = $"AI hidden internal note {label}",
                    },
                    NewKey("ai-consume"));
                Assert.Equal(HttpStatusCode.OK, consume.StatusCode);

                using var admin = await CreateAdminClientAsync();
                var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Operations {label}");
                using var client = fixture.CreateClient();

                var before = await ReadOperationsCountsAsync(tenant.Slug);
                using var stockResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/inventory/stock?branch_id={flow.BranchId}",
                    issued.Key);
                var stockBody = await stockResponse.Content.ReadAsStringAsync();
                Assert.Equal(HttpStatusCode.OK, stockResponse.StatusCode);
                var stock = JsonSerializer.Deserialize<AiInventoryStockPageDto>(stockBody, JsonOptions)!;
                var pageItem = Assert.Single(stock.Items, entry => entry.ItemId == item.Id);
                Assert.Equal($"AI Stock {label}", pageItem.ItemName);
                Assert.Equal("Kg", pageItem.Unit);
                Assert.Equal(flow.BranchId, pageItem.BranchId);
                Assert.Equal(7m, pageItem.OnHand);
                Assert.Equal(2m, pageItem.ReorderLevel);
                Assert.True(pageItem.TracksExpiry);
                Assert.Equal(5, pageItem.NearExpiryDays);
                Assert.Equal(3, pageItem.Batches.Count);
                var expired = Assert.Single(pageItem.ExpiredBatches);
                Assert.Equal(expiredBatch.Id, expired.BatchId);
                Assert.Equal(4m, expired.RemainingQuantity);
                Assert.Equal(todayCairo.AddDays(-1), expired.ExpiryDate);
                Assert.Equal(-1, expired.DaysToExpiry);
                var expiring = Assert.Single(pageItem.ExpiringBatches);
                Assert.Equal(expiringBatch.Id, expiring.BatchId);
                Assert.Equal(1m, expiring.RemainingQuantity);
                Assert.Equal(5, expiring.DaysToExpiry);
                Assert.DoesNotContain(pageItem.ExpiredBatches, batch => batch.BatchId == laterBatch.Id);
                Assert.DoesNotContain(pageItem.ExpiringBatches, batch => batch.BatchId == laterBatch.Id);
                Assert.Contains(pageItem.Batches, batch => batch.BatchId == laterBatch.Id);

                using var movementsResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/inventory/movements?branch_id={flow.BranchId}&from={todayCairo:yyyy-MM-dd}&to={todayCairo.AddDays(1):yyyy-MM-dd}",
                    issued.Key);
                var movementsBody = await movementsResponse.Content.ReadAsStringAsync();
                Assert.Equal(HttpStatusCode.OK, movementsResponse.StatusCode);
                var movements = JsonSerializer.Deserialize<AiInventoryMovementPageDto>(movementsBody, JsonOptions)!;
                var itemMovements = movements.Items.Where(entry => entry.ItemId == item.Id).ToArray();
                Assert.Equal(3, itemMovements.Count(entry => entry.Type == "Receive"));
                Assert.Equal(1, itemMovements.Count(entry => entry.Type == "Consume"));
                Assert.All(itemMovements, entry =>
                {
                    Assert.Equal($"AI Stock {label}", entry.ItemName);
                    Assert.Equal(flow.BranchId, entry.BranchId);
                });
                var consumeMovement = Assert.Single(itemMovements, entry => entry.Type == "Consume");
                Assert.Equal(-2m, consumeMovement.Quantity);
                Assert.DoesNotContain("hidden internal note", movementsBody, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("reason", movementsBody, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("createdBy", movementsBody, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("reason", stockBody, StringComparison.OrdinalIgnoreCase);

                using var pagedResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/inventory/movements?branch_id={flow.BranchId}&from={todayCairo:yyyy-MM-dd}&to={todayCairo.AddDays(1):yyyy-MM-dd}&page=1&pageSize=2",
                    issued.Key);
                var paged = await ReadAsync<AiInventoryMovementPageDto>(pagedResponse, HttpStatusCode.OK);
                Assert.Equal(2, paged.Items.Count);
                Assert.Equal(1, paged.Page);
                Assert.Equal(2, paged.PageSize);
                Assert.True(paged.HasNextPage);
                Assert.Null(paged.TotalCount);

                Assert.Equal(before, await ReadOperationsCountsAsync(tenant.Slug));
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        [Fact]
        public async Task AiStaffAttendanceReportsRoleActiveAndOpenShiftForTheCafeLocalDate()
        {
            var tenant = fixture.Tenants[0];
            var label = "AiAtt" + Guid.NewGuid().ToString("N")[..8];
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            await SetCafeTimezoneAsync(tenant.Slug, "Africa/Cairo");
            try
            {
                var todayCairo = CairoToday();
                var roleName = $"AI Role {label}";
                using var roleResponse = await flow.PostAsync(
                    "/roles",
                    new { name = roleName, permissionCodes = RolePermissions });
                var role = await ReadAsync<AiRoleDto>(roleResponse, HttpStatusCode.Created);

                var onShiftStaff = await CreateStaffAsync(flow, tenant.Slug, flow.BranchId, $"On Shift {label}");
                using var assignRole = await flow.PutAsync(
                    $"/staff/{onShiftStaff.Id}/roles",
                    new { roleIds = new[] { role.Id } });
                Assert.Equal(HttpStatusCode.NoContent, assignRole.StatusCode);

                var inactiveStaff = await CreateStaffAsync(flow, tenant.Slug, flow.BranchId, $"Inactive {label}");
                using var deactivate = await flow.PostAsync($"/staff/{inactiveStaff.Id}/deactivate", body: null);
                Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

                var overnightStaff = await CreateStaffAsync(flow, tenant.Slug, flow.BranchId, $"Overnight {label}");

                var now = DateTimeOffset.UtcNow;
                var dayRange = DashboardDayRange(todayCairo);
                var elapsedToday = now - dayRange.From;
                var openRecord = AttendanceRecord.CheckInFromDevice(
                    Guid.CreateVersion7(),
                    flow.BranchId,
                    onShiftStaff.Id,
                    dayRange.From + (elapsedToday * 3 / 4),
                    now);
                var closedRecord = AttendanceRecord.CheckInFromDevice(
                    Guid.CreateVersion7(),
                    flow.BranchId,
                    inactiveStaff.Id,
                    dayRange.From + (elapsedToday / 4),
                    now);
                closedRecord.CheckOutFromDevice(dayRange.From + (elapsedToday / 2), now);
                var overnightRecord = AttendanceRecord.CheckInFromDevice(
                    Guid.CreateVersion7(),
                    flow.BranchId,
                    overnightStaff.Id,
                    dayRange.From.AddMinutes(-30),
                    now);
                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    db.AttendanceRecords.AddRange(openRecord, closedRecord, overnightRecord);
                    await db.SaveChangesAsync();
                }

                using var admin = await CreateAdminClientAsync();
                var issued = await IssueKeyAsync(admin, tenant.TenantId, $"Attendance {label}");
                using var client = fixture.CreateClient();

                var before = await ReadOperationsCountsAsync(tenant.Slug);
                using var response = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/staff/attendance?branch_id={flow.BranchId}&date={todayCairo:yyyy-MM-dd}",
                    issued.Key);
                var body = await response.Content.ReadAsStringAsync();
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var page = JsonSerializer.Deserialize<AiStaffAttendancePageDto>(body, JsonOptions)!;
                Assert.Equal(3, page.Items.Count);

                var onShift = Assert.Single(page.Items, entry => entry.StaffId == onShiftStaff.Id);
                Assert.Equal(openRecord.Id, onShift.Id);
                Assert.Equal(flow.BranchId, onShift.BranchId);
                Assert.Contains(roleName, onShift.Roles);
                Assert.True(onShift.Active);
                Assert.True(onShift.OnShift);
                Assert.Null(onShift.CheckOutAt);
                Assert.Equal("Device", onShift.Source);

                var inactive = Assert.Single(page.Items, entry => entry.StaffId == inactiveStaff.Id);
                Assert.Equal(closedRecord.Id, inactive.Id);
                Assert.Empty(inactive.Roles);
                Assert.False(inactive.Active);
                Assert.False(inactive.OnShift);
                Assert.NotNull(inactive.CheckOutAt);

                var overnight = Assert.Single(page.Items, entry => entry.StaffId == overnightStaff.Id);
                Assert.Equal(overnightRecord.Id, overnight.Id);
                Assert.Empty(overnight.Roles);
                Assert.True(overnight.Active);
                Assert.True(overnight.OnShift);

                Assert.DoesNotContain($"On Shift {label}", body, StringComparison.Ordinal);
                Assert.DoesNotContain($"Inactive {label}", body, StringComparison.Ordinal);
                Assert.DoesNotContain("fullName", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("email", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("phone", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("staffName", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("branchName", body, StringComparison.OrdinalIgnoreCase);

                using var earlierResponse = await SendAiAsync(
                    client,
                    HttpMethod.Get,
                    tenant.Slug,
                    $"/ai/staff/attendance?branch_id={flow.BranchId}&date={todayCairo.AddDays(-2):yyyy-MM-dd}",
                    issued.Key);
                var earlier = await ReadAsync<AiStaffAttendancePageDto>(earlierResponse, HttpStatusCode.OK);
                Assert.Empty(earlier.Items);

                Assert.Equal(before, await ReadOperationsCountsAsync(tenant.Slug));
            }
            finally
            {
                await SetCafeTimezoneAsync(tenant.Slug, "UTC");
            }
        }

        [Fact]
        public async Task AiOperationsRoutesRequireTheTenantKeyAndRejectUnknownOrInvalidParameters()
        {
            var tenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            using var admin = await CreateAdminClientAsync();
            var issued = await IssueKeyAsync(admin, tenant.TenantId, $"OperationsContract {Guid.NewGuid():N}");
            var otherKey = await IssueKeyAsync(admin, otherTenant.TenantId, $"OperationsOther {Guid.NewGuid():N}");
            using var client = fixture.CreateClient();

            var validPaths = new[]
            {
                "/ai/inventory/stock",
                "/ai/inventory/movements?from=2026-01-10&to=2026-01-12",
                "/ai/staff/attendance?date=2026-01-10",
            };

            foreach (var path in validPaths)
            {
                using var valid = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

                using var missing = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, key: null);
                Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);

                using var wrongTenant = await SendAiAsync(client, HttpMethod.Get, otherTenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.Unauthorized, wrongTenant.StatusCode);

                using var otherKeyOnTenant = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, otherKey.Key);
                Assert.Equal(HttpStatusCode.Unauthorized, otherKeyOnTenant.StatusCode);
            }

            var badRequests = new[]
            {
                "/ai/inventory/stock?unknown=1",
                "/ai/inventory/stock?from=2026-01-10&to=2026-01-12",
                "/ai/inventory/stock?status=Receive",
                "/ai/inventory/stock?page=0",
                "/ai/inventory/stock?pageSize=101",
                "/ai/inventory/movements?from=2026-01-10&to=2026-01-12&unknown=1",
                "/ai/inventory/movements?from=2026-01-10&to=2026-01-12&status=Receive",
                "/ai/inventory/movements?from=2026-01-10",
                "/ai/inventory/movements?to=2026-01-12",
                "/ai/inventory/movements?from=2026-01-10&to=2026-01-10",
                "/ai/inventory/movements?from=2026-01-01&to=2027-01-03",
                "/ai/inventory/movements?from=2026-01-10&to=2026-01-12&pageSize=101",
                "/ai/staff/attendance",
                "/ai/staff/attendance?date=2026-01-10&unknown=1",
                "/ai/staff/attendance?date=2026-01-10&group_by=day",
                "/ai/staff/attendance?date=2026-01-10&page=0",
                "/ai/staff/attendance?date=2026-01-10&pageSize=101",
            };

            foreach (var path in badRequests)
            {
                using var response = await SendAiAsync(client, HttpMethod.Get, tenant.Slug, path, issued.Key);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        private static DateOnly CairoToday()
        {
            var cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, cairo).DateTime);
        }

        private static (DateTimeOffset From, DateTimeOffset To) DashboardDayRange(DateOnly date)
        {
            var cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
            var localStart = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            var localEnd = date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            return (
                new DateTimeOffset(localStart, cairo.GetUtcOffset(localStart)).ToUniversalTime(),
                new DateTimeOffset(localEnd, cairo.GetUtcOffset(localEnd)).ToUniversalTime());
        }

        private static Task<HttpResponseMessage> SendOwnerAsync(
            HttpClient owner,
            string slug,
            HttpMethod method,
            string path,
            object? body,
            string? idempotencyKey = null) =>
            CriticalFlowScenario.SendAsync(
                owner,
                method,
                slug,
                path,
                body,
                idempotencyKey is null ? null : new[] { ("Idempotency-Key", idempotencyKey) });

        private static async Task<AiInventoryBatchDto> ReceiveBatchAsync(
            HttpClient owner,
            string slug,
            Guid branchId,
            Guid itemId,
            decimal quantity,
            DateOnly receivedDate,
            DateOnly expiryDate,
            string label)
        {
            using var response = await SendOwnerAsync(
                owner,
                slug,
                HttpMethod.Post,
                $"/inventory/branches/{branchId}/batches",
                new
                {
                    itemId,
                    receivedQuantity = quantity,
                    receivedDate,
                    expiryDate,
                },
                NewKey($"ai-batch-{label}"));
            return await CriticalFlowScenario.ReadAsync<AiInventoryBatchDto>(response, HttpStatusCode.Created);
        }

        private static async Task<AiStaffDto> CreateStaffAsync(
            CriticalFlowScenario flow,
            string slug,
            Guid branchId,
            string fullName)
        {
            using var response = await flow.PostAsync(
                "/staff",
                new
                {
                    fullName,
                    email = $"ai-staff-{Guid.NewGuid():N}@cafehub.test",
                    phoneNumber = "01000000077",
                    branchId,
                    password = CafeHubAppFixture.OwnerPassword,
                });
            return await CriticalFlowScenario.ReadAsync<AiStaffDto>(response, HttpStatusCode.Created);
        }

        private async Task<OperationsCounts> ReadOperationsCountsAsync(string slug)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return new OperationsCounts(
                await db.InventoryItems.CountAsync(),
                await db.InventoryBatches.CountAsync(),
                await db.StockMovements.CountAsync(),
                await db.InventoryAlerts.CountAsync(),
                await db.AttendanceRecords.CountAsync(),
                await db.TenantAuditRecords.CountAsync());
        }

        private sealed record OperationsCounts(
            int InventoryItems,
            int InventoryBatches,
            int StockMovements,
            int InventoryAlerts,
            int AttendanceRecords,
            int TenantAudits);

        private sealed record AiInventoryItemDto(Guid Id);

        private sealed record AiInventoryBatchDto(Guid Id);

        private sealed record AiRoleDto(Guid Id);

        private sealed record AiStaffDto(Guid Id);

        private sealed record AiInventoryStockBatchDto(
            Guid BatchId,
            decimal RemainingQuantity,
            DateOnly ExpiryDate,
            int DaysToExpiry);

        private sealed record AiInventoryStockItemDto(
            Guid ItemId,
            string ItemName,
            string Unit,
            Guid BranchId,
            decimal OnHand,
            decimal ReorderLevel,
            bool TracksExpiry,
            int NearExpiryDays,
            IReadOnlyList<AiInventoryStockBatchDto> Batches,
            IReadOnlyList<AiInventoryStockBatchDto> ExpiredBatches,
            IReadOnlyList<AiInventoryStockBatchDto> ExpiringBatches);

        private sealed record AiInventoryStockPageDto(IReadOnlyList<AiInventoryStockItemDto> Items);

        private sealed record AiInventoryMovementDto(
            Guid Id,
            Guid ItemId,
            string ItemName,
            Guid BranchId,
            Guid BatchId,
            string Type,
            decimal Quantity,
            DateTimeOffset CreatedAt);

        private sealed record AiInventoryMovementPageDto(
            IReadOnlyList<AiInventoryMovementDto> Items,
            int Page,
            int PageSize,
            int? TotalCount,
            bool HasNextPage);

        private sealed record AiStaffAttendanceDto(
            Guid Id,
            Guid StaffId,
            Guid BranchId,
            IReadOnlyList<string> Roles,
            bool Active,
            bool OnShift,
            DateTimeOffset CheckInAt,
            DateTimeOffset? CheckOutAt,
            string Source);

        private sealed record AiStaffAttendancePageDto(IReadOnlyList<AiStaffAttendanceDto> Items);
    }
}
