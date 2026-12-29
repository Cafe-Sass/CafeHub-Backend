using CafeHub.Application.Identity;
using CafeHub.Application.Orders;

namespace CafeHub.WebApi.Hubs
{
    public static class OrderHubGroups
    {
        public static string Owner(Guid tenantId) => $"tenant:{tenantId:D}:orders:owner";

        public static string BranchAll(Guid tenantId, Guid branchId) =>
            $"tenant:{tenantId:D}:branch:{branchId:D}:orders:all";

        public static string BranchUnrouted(Guid tenantId, Guid branchId) =>
            $"tenant:{tenantId:D}:branch:{branchId:D}:orders:unrouted";

        public static string Station(Guid tenantId, Guid branchId, Guid stationId) =>
            $"tenant:{tenantId:D}:branch:{branchId:D}:orders:station:{stationId:D}";

        public static IReadOnlyList<string> ForConnection(
            Guid tenantId,
            TenantAccountAccess account,
            Guid? branchId,
            IReadOnlyList<Guid>? visibleStationIds)
        {
            ArgumentNullException.ThrowIfNull(account);

            if (!account.IsStaff)
            {
                return [Owner(tenantId)];
            }

            if (branchId is not { } branch)
            {
                return [];
            }

            if (visibleStationIds is null)
            {
                return [BranchAll(tenantId, branch)];
            }

            return
            [
                BranchUnrouted(tenantId, branch),
                .. visibleStationIds
                    .Distinct()
                    .OrderBy(stationId => stationId)
                    .Select(stationId => Station(tenantId, branch, stationId)),
            ];
        }

        public static IReadOnlyList<string> ForChange(Guid tenantId, OrderChange change)
        {
            ArgumentNullException.ThrowIfNull(change);

            var groups = new List<string> { Owner(tenantId), BranchAll(tenantId, change.BranchId) };
            if (change.HasUnroutedItems || change.StationIds.Count == 0)
            {
                groups.Add(BranchUnrouted(tenantId, change.BranchId));
            }

            groups.AddRange(change.StationIds
                .Distinct()
                .OrderBy(stationId => stationId)
                .Select(stationId => Station(tenantId, change.BranchId, stationId)));

            return groups;
        }
    }
}
