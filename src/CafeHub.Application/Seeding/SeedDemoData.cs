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
    }
}
