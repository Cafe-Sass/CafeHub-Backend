using CafeHub.Application.Identity;
using CafeHub.Application.Plans.Commands;

namespace CafeHub.Application.Seeding
{
    public sealed record SeedPlanDefinition(
        string Key,
        string Name,
        decimal Price,
        string Currency,
        string Period,
        IReadOnlyList<PlanEntitlementRequest> Entitlements);

    public sealed record SeedRoleDefinition(string Name, IReadOnlyList<string> Permissions);

    public sealed record SeedStaffDefinition(
        string EmailPrefix,
        string FullName,
        string RoleName,
        IReadOnlyList<string>? PersonalPermissions = null);

    public sealed record SeedBranchDefinition(string Name, string Address, string ContactPhone);

    public sealed record SeedCafeDefinition(
        string Slug,
        string Name,
        string OwnerEmail,
        string OwnerName,
        string EmailDomain,
        SeedPlanDefinition Plan,
        IReadOnlyList<SeedBranchDefinition> Branches,
        IReadOnlyList<SeedRoleDefinition> Roles,
        IReadOnlyList<SeedStaffDefinition> Staff);

    public static class SeedDemoData
    {
        public const string NagmaSlug = "demo-nagma";
        public const string NagmaName = "قهوة نجمة";
        public const string NagmaOwnerEmail = "owner@demo-nagma.test";
        public const string NagmaOwnerName = "مالك نجمة";
        public const string NagmaPaymentLink = "https://pay.example.test/demo-nagma";

        public const string QamarSlug = "demo-qamar";
        public const string QamarName = "قهوة قمر";
        public const string QamarOwnerEmail = "owner@demo-qamar.test";
        public const string QamarOwnerName = "مالك قمر";
        public const string QamarPaymentLink = "https://pay.example.test/demo-qamar";

        public const string PendingEmail = "pending@demo-cafehub.test";
        public const string PendingName = "طلب قيد الدفع";
        public const string PendingCafeName = "مقهى قيد المراجعة";
        public const string PendingSlug = "demo-pending";

        public const string RejectedEmail = "rejected@demo-cafehub.test";
        public const string RejectedName = "طلب مرفوض";
        public const string RejectedCafeName = "مقهى مرفوض";
        public const string RejectedSlug = "demo-rejected";
        public const string RejectedReason = "Example rejection for the admin review screen.";

        public static SeedPlanDefinition NagmaPlan { get; } = new(
            "demo-basic",
            "Demo Basic",
            299m,
            "egp",
            "Monthly",
            [new PlanEntitlementRequest("max_tables", "10"), new PlanEntitlementRequest("max_staff", "5")]);

        public static SeedPlanDefinition QamarPlan { get; } = new(
            "demo-pro",
            "Demo Pro",
            599m,
            "egp",
            "Monthly",
            [new PlanEntitlementRequest("max_tables", "50"), new PlanEntitlementRequest("max_staff", "25")]);

        private static IReadOnlyList<SeedRoleDefinition> DemoRoles { get; } =
        [
            new SeedRoleDefinition(
                "Manager",
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.OrdersCaptain,
                    TenantPermissions.MissesView,
                    TenantPermissions.BillsView,
                    TenantPermissions.BillsClose,
                    TenantPermissions.PaymentsCashConfirm,
                    TenantPermissions.PaymentsOnlineReview,
                    TenantPermissions.RefundsView,
                    TenantPermissions.RefundsManage,
                    TenantPermissions.InventoryView,
                    TenantPermissions.InventoryReceive,
                    TenantPermissions.InventoryMove,
                    TenantPermissions.InventoryManage,
                    TenantPermissions.CafeInventoryManage,
                    TenantPermissions.MenuManage,
                    TenantPermissions.CafeMenuManage,
                    TenantPermissions.MenuAvailability,
                    TenantPermissions.MenuImport,
                    TenantPermissions.CafeMenuImport,
                    TenantPermissions.PromotionsManage,
                    TenantPermissions.CafePromotionsManage,
                    TenantPermissions.PrintersManage,
                    TenantPermissions.StaffRead,
                    TenantPermissions.StaffManage,
                    TenantPermissions.ReportsView,
                    TenantPermissions.InsightsView,
                    TenantPermissions.AttendanceView,
                    TenantPermissions.AttendanceManage,
                    TenantPermissions.CafeAttendanceManage,
                    TenantPermissions.AttendanceQrManage,
                    TenantPermissions.GuestsMute,
                    TenantPermissions.GuestsMuteAudit,
                    TenantPermissions.TablesManage,
                    TenantPermissions.StationsManage,
                    TenantPermissions.WifiManage,
                    TenantPermissions.CafeWifiManage,
                    TenantPermissions.WifiLookup,
                ]),
            new SeedRoleDefinition(
                "Captain",
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.OrdersCaptain,
                    TenantPermissions.MissesView,
                    TenantPermissions.TablesManage,
                    TenantPermissions.StaffRead,
                ]),
            new SeedRoleDefinition(
                "Cashier",
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.BillsView,
                    TenantPermissions.BillsClose,
                    TenantPermissions.PaymentsCashConfirm,
                    TenantPermissions.PaymentsOnlineReview,
                    TenantPermissions.RefundsView,
                    TenantPermissions.RefundsManage,
                ]),
            new SeedRoleDefinition(
                "Barista",
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.MissesView,
                    TenantPermissions.StationsManage,
                ]),
            new SeedRoleDefinition(
                "Head of Barista",
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.MissesView,
                    TenantPermissions.StationsManage,
                    TenantPermissions.InventoryView,
                    TenantPermissions.InventoryReceive,
                ]),
        ];

        private static IReadOnlyList<SeedStaffDefinition> DemoStaff { get; } =
        [
            new SeedStaffDefinition("manager", "مدير الفرع", "Manager"),
            new SeedStaffDefinition("captain", "كابتن الصالة", "Captain"),
            new SeedStaffDefinition("cashier", "أمين الكاشير", "Cashier"),
            new SeedStaffDefinition("barista", "باريستا", "Barista"),
            new SeedStaffDefinition(
                "head.barista",
                "رئيس الباريستا",
                "Head of Barista",
                [TenantPermissions.CafeInventoryManage]),
        ];

        public static SeedCafeDefinition Nagma { get; } = new(
            NagmaSlug,
            NagmaName,
            NagmaOwnerEmail,
            NagmaOwnerName,
            "demo-nagma.test",
            NagmaPlan,
            [
                new SeedBranchDefinition("الفرع الرئيسي", "شارع النيل، القاهرة", "+20 100 000 0001"),
                new SeedBranchDefinition("فرع الكورنيش", "كورنيش النيل، القاهرة", "+20 100 000 0002"),
            ],
            DemoRoles,
            DemoStaff);

        public static SeedCafeDefinition Qamar { get; } = new(
            QamarSlug,
            QamarName,
            QamarOwnerEmail,
            QamarOwnerName,
            "demo-qamar.test",
            QamarPlan,
            [
                new SeedBranchDefinition("الفرع الرئيسي", "شارع التحرير، القاهرة", "+20 100 000 0011"),
                new SeedBranchDefinition("فرع المول", "مول مصر، القاهرة", "+20 100 000 0012"),
            ],
            DemoRoles,
            DemoStaff);

        public static IReadOnlyList<SeedCafeDefinition> Cafes { get; } = [Nagma, Qamar];
    }
}
