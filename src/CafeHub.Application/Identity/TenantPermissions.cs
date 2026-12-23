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
        public const string CafeAttendanceManage = "cafe.attendance.manage";
        public const string CafeInventoryManage = "cafe.inventory.manage";
        public const string CafeMenuImport = "cafe.menu.import";
        public const string CafeMenuManage = "cafe.menu.manage";
        public const string CafePromotionsManage = "cafe.promotions.manage";
        public const string CafeWifiManage = "cafe.wifi.manage";

        private static readonly HashSet<string> OwnerOnlyCodes = new(StringComparer.Ordinal)
        {
            RolesManage,
            BranchesManage,
            CafeProfileManage,
            SubscriptionManage,
            PaymentsSettingsManage,
        };

        private static readonly HashSet<string> CafeCodes = new(StringComparer.Ordinal)
        {
            CafeAttendanceManage,
            CafeInventoryManage,
            CafeMenuImport,
            CafeMenuManage,
            CafePromotionsManage,
            CafeWifiManage,
        };

        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(
            new[] { AttendanceManage, AttendanceQrManage, AttendanceView, BillsClose, BillsView, BranchesManage, BranchesRead, CafeProfileManage, CafeAttendanceManage, CafeInventoryManage, CafeMenuImport, CafeMenuManage, CafePromotionsManage, CafeWifiManage, GuestsMute, GuestsMuteAudit, InsightsView, InventoryManage, InventoryMove, InventoryReceive, InventoryView, MenuAvailability, MenuImport, MenuManage, OrdersCaptain, OrdersDecide, MissesView, OrdersView, PaymentsCashConfirm, PaymentsOnlineReview, PaymentsSettingsManage, PrintersManage, PromotionsManage, RefundsManage, RefundsView, ReportsView, RolesManage, StaffManage, StaffRead, StationsManage, SubscriptionManage, TablesManage, WifiLookup, WifiManage });

        public static TenantPermissionScope ScopeOf(string? code) =>
            code is not null && OwnerOnlyCodes.Contains(code) ? TenantPermissionScope.OwnerOnly
            : code is not null && CafeCodes.Contains(code) ? TenantPermissionScope.Cafe
            : TenantPermissionScope.Branch;

        public static bool IsOwnerOnly(string? code) =>
            ScopeOf(code) == TenantPermissionScope.OwnerOnly;

        public static bool IsStaffGrant(string? code) =>
            code is not null && ScopeOf(code) != TenantPermissionScope.OwnerOnly && All.Contains(code, StringComparer.Ordinal);

        public static IReadOnlyList<string> StaffUnion(IEnumerable<string?> grants) =>
            All.Where(code => ScopeOf(code) != TenantPermissionScope.OwnerOnly && grants.Contains(code, StringComparer.Ordinal)).ToArray();
    }
}
