namespace CafeHub.Application.Insights
{
    public static class InsightsLinkTargets
    {
        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(
            new[]
            {
                "dashboard",
                "orders?status=Rejected",
                "bills?status=Open",
                "payments?status=PendingReview",
                "refund-requests",
                "inventory/stock",
                "inventory/movements",
                "staff/attendance",
                "wifi/summary",
                "sales/summary",
                "payments/exceptions",
                "menu/items",
            });

        private static readonly HashSet<string> Allowed = new(All, StringComparer.Ordinal);

        public static bool IsAllowed(string? value) =>
            value is not null && Allowed.Contains(value);
    }
}
