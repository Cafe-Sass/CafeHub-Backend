namespace CafeHub.Application.Identity
{
    public static class TenantPermissions
    {
        public const string ClaimType = "cafehub.permission";
        public const string AttendanceManage = "attendance.manage";
        public const string AttendanceQrManage = "attendance.qr.manage";
        public const string AttendanceView = "attendance.view";
        public const string StaffRead = "staff.read";
        public const string StationsManage = "stations.manage";
        public const string TablesManage = "tables.manage";
        public const string MenuAvailability = "menu.availability";
        public const string MenuImport = "menu.import";
        public const string MenuManage = "menu.manage";
        public const string OrdersView = "orders.view";
        public const string OrdersDecide = "orders.decide";
        public const string OrdersCaptain = "orders.captain";
        public const string PaymentsCashConfirm = "payments.cash.confirm";
        public const string PaymentsSettingsManage = "payments.settings.manage";
        public const string PaymentsOnlineReview = "payments.online.review";
        public const string MissesView = "orders.misses.view";
        public const string StaffManage = "staff.manage";
        public const string RolesManage = "roles.manage";
        public const string CafeProfileManage = "cafe-profile.manage";
        public const string GuestsMute = "guests.mute";
        public const string GuestsMuteAudit = "guests.mute.audit";
        public const string InsightsView = "insights.view";
        public const string InventoryManage = "inventory.manage";
        public const string InventoryMove = "inventory.move";
        public const string InventoryReceive = "inventory.receive";
        public const string InventoryView = "inventory.view";
        public const string BranchesRead = "branches.read";
        public const string BranchesManage = "branches.manage";
        public const string BillsView = "bills.view";
        public const string BillsClose = "bills.close";
        public const string RefundsManage = "refunds.manage";
        public const string RefundsView = "refunds.view";
        public const string ReportsView = "reports.view";
        public const string WifiManage = "wifi.manage";
        public const string WifiLookup = "wifi.lookup";
        public const string PrintersManage = "printers.manage";
        public const string PromotionsManage = "promotions.manage";
        public const string SubscriptionManage = "subscription.manage";

        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(
            new[] { AttendanceManage, AttendanceQrManage, AttendanceView, BillsClose, BillsView, BranchesManage, BranchesRead, CafeProfileManage, GuestsMute, GuestsMuteAudit, InsightsView, InventoryManage, InventoryMove, InventoryReceive, InventoryView, MenuAvailability, MenuImport, MenuManage, OrdersCaptain, OrdersDecide, MissesView, OrdersView, PaymentsCashConfirm, PaymentsOnlineReview, PaymentsSettingsManage, PrintersManage, PromotionsManage, RefundsManage, RefundsView, ReportsView, RolesManage, StaffManage, StaffRead, StationsManage, SubscriptionManage, TablesManage, WifiLookup, WifiManage });

        public static bool IsOwnerOnly(string? code) =>
            code is RolesManage or BranchesManage or CafeProfileManage or SubscriptionManage;

        public static bool IsStaffGrant(string? code) =>
            !IsOwnerOnly(code) && All.Contains(code, StringComparer.Ordinal);

        public static IReadOnlyList<string> StaffUnion(IEnumerable<string?> grants) =>
            All.Where(code => !IsOwnerOnly(code) && grants.Contains(code, StringComparer.Ordinal)).ToArray();
    }
}
