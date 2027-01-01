using CafeHub.Application.Identity;

namespace CafeHub.WebApi.Hubs
{
    public static class InsightsHubGroups
    {
        public static string Owner(Guid tenantId) => $"tenant:{tenantId:D}:insights:all";

        public static string Branch(Guid tenantId, Guid branchId) =>
            $"tenant:{tenantId:D}:branch:{branchId:D}:insights";

        public static IReadOnlyList<string> ForConnection(
            Guid tenantId,
            TenantAccountAccess account,
            Guid? branchId)
        {
            ArgumentNullException.ThrowIfNull(account);

            if (!account.IsStaff)
            {
                return [Owner(tenantId)];
            }

            return branchId is { } branch ? [Branch(tenantId, branch)] : [];
        }
    }
}
