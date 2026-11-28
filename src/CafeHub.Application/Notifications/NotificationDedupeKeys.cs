namespace CafeHub.Application.Notifications
{
    public static class NotificationDedupeKeys
    {
        public static string TenantReady(Guid tenantId)
        {
            return $"TenantReady:{tenantId:D}";
        }

        public static string InventoryAlert(Guid alertId)
        {
            return $"InventoryAlert:{alertId:D}";
        }

        public static string RenewalRequested(Guid renewalRequestId)
        {
            return $"RenewalRequested:{renewalRequestId:D}";
        }
    }
}
