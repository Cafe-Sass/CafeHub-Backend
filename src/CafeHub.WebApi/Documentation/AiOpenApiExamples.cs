using System.Text.Json;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Insights.DTOs;
using CafeHub.Application.Pagination;

namespace CafeHub.WebApi.Documentation
{
    internal static class AiOpenApiExamples
    {
        private static readonly Guid BranchId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid CategoryId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid ProductId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid OrderId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid PaymentId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly Guid ItemId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid BatchId = Guid.Parse("77777777-7777-7777-7777-777777777777");
        private static readonly Guid MovementId = Guid.Parse("88888888-8888-8888-8888-888888888888");
        private static readonly Guid StaffId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid AttendanceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid CardId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

        public static IReadOnlyDictionary<string, string> ByPath { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["/t/{slug}/api/v1/ai/branches"] = Serialize(new[]
                {
                    new AiBranchItem(BranchId, "Main Branch", "Daily 09:00-23:00", "Active", "Active"),
                }),
                ["/t/{slug}/api/v1/ai/orders"] = Serialize(OffsetPage<AiOrderItem>.Create(
                    [
                        new AiOrderItem(
                            OrderId,
                            BranchId,
                            "Pending",
                            DateTimeOffset.Parse("2026-12-31T09:15:00Z"),
                            12,
                            [new AiOrderLine(ProductId, "Espresso", 2)]),
                    ],
                    1,
                    20,
                    null)),
                ["/t/{slug}/api/v1/ai/menu/items"] = Serialize(new[]
                {
                    new AiMenuItem(ProductId, "Espresso", CategoryId, "Hot Drinks", 35m, "egp", true),
                }),
                ["/t/{slug}/api/v1/ai/sales/summary"] = Serialize(new AiSalesSummary(
                    new DateOnly(2026, 12, 24),
                    new DateOnly(2026, 12, 31),
                    BranchId,
                    "day",
                    275m,
                    240m,
                    8,
                    [
                        new AiSalesBucket("2026-12-24", 125m, 4),
                        new AiSalesBucket("2026-12-25", 150m, 4),
                    ])),
                ["/t/{slug}/api/v1/ai/sales/items"] = Serialize(OffsetPage<AiSalesItem>.Create(
                    [new AiSalesItem(ProductId, "Espresso", 14, 490m)],
                    1,
                    20,
                    null)),
                ["/t/{slug}/api/v1/ai/payments/exceptions"] = Serialize(
                    OffsetPage<AiPaymentExceptionItem>.Create(
                        [
                            new AiPaymentExceptionItem(
                                "PendingProof",
                                PaymentId,
                                BranchId,
                                120m,
                                DateTimeOffset.Parse("2026-12-30T18:05:00Z")),
                        ],
                        1,
                        20,
                        null)),
                ["/t/{slug}/api/v1/ai/wifi/summary"] = Serialize(new AiWifiSummary(
                    12,
                    4,
                    new AiWifiTokenCounts(8, 5, 1, 14),
                    "CafeWide")),
                ["/t/{slug}/api/v1/ai/inventory/stock"] = Serialize(
                    OffsetPage<AiInventoryStockItem>.Create(
                        [
                            new AiInventoryStockItem(
                                ItemId,
                                "Espresso Beans",
                                "Kg",
                                BranchId,
                                4.5m,
                                2m,
                                true,
                                7,
                                [
                                    new AiInventoryBatch(BatchId, 1.5m, new DateOnly(2026, 12, 28), -3),
                                    new AiInventoryBatch(
                                        Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                                        3m,
                                        new DateOnly(2027, 1, 3),
                                        3),
                                ],
                                [new AiInventoryBatch(BatchId, 1.5m, new DateOnly(2026, 12, 28), -3)],
                                [
                                    new AiInventoryBatch(
                                        Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                                        3m,
                                        new DateOnly(2027, 1, 3),
                                        3),
                                ]),
                        ],
                        1,
                        20,
                        null)),
                ["/t/{slug}/api/v1/ai/inventory/movements"] = Serialize(
                    OffsetPage<AiInventoryMovement>.Create(
                        [
                            new AiInventoryMovement(
                                MovementId,
                                ItemId,
                                "Espresso Beans",
                                BranchId,
                                BatchId,
                                "Consume",
                                -0.5m,
                                DateTimeOffset.Parse("2026-12-30T10:20:00Z")),
                        ],
                        1,
                        20,
                        null)),
                ["/t/{slug}/api/v1/ai/staff/attendance"] = Serialize(
                    OffsetPage<AiStaffAttendanceItem>.Create(
                        [
                            new AiStaffAttendanceItem(
                                AttendanceId,
                                StaffId,
                                BranchId,
                                ["Barista"],
                                true,
                                false,
                                DateTimeOffset.Parse("2026-12-30T08:00:00Z"),
                                DateTimeOffset.Parse("2026-12-30T16:00:00Z"),
                                "Qr"),
                        ],
                        1,
                        20,
                        null)),
                ["/t/{slug}/api/v1/ai/insights"] = Serialize(
                    new AiInsightIngestResponse("run-2026-12-31-001", 1, 1, 0, 0, 0)),
                [AiOpenApiDocumentTransformer.DismissPath] = Serialize(
                    new DismissInsightResponse(CardId, "Dismissed")),
            };

        public static IReadOnlyDictionary<string, string> RequestByPath { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["/t/{slug}/api/v1/ai/insights"] = Serialize(new
                {
                    runId = "run-2026-12-31-001",
                    validUntil = "2027-01-01T00:00:00Z",
                    cards = new[]
                    {
                        new
                        {
                            cardKey = "sales-collected-gap-2026-12-31",
                            branchId = BranchId,
                            title = "Sales and collected amounts do not match",
                            observation = "Sales exceed collected payments by 40 over the last 7 days.",
                            whyItMatters = "The gap may be an unpaid bill or a missing payment confirmation.",
                            suggestedAction = "Compare the closed bills with the confirmed payments.",
                            evidence = new[] { new { key = "salesCollectedGap", value = 40m } },
                            evidenceStrength = "High",
                            severity = "High",
                            link = "dashboard",
                        },
                    },
                }),
            };

        private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    }
}
