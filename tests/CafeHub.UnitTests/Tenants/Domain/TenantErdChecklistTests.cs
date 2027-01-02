using System.Reflection;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Tenants.Domain
{
    public sealed class TenantErdChecklistTests
    {
        private static readonly string[] ErdTables =
        [
            "tenant_users",
            "tenant_roles",
            "tenant_user_roles",
            "tenant_user_claims",
            "tenant_role_claims",
            "branches",
            "ai_insight_cards",
            "ai_insight_runs",
            "branch_tables",
            "stations",
            "menu_categories",
            "products",
            "product_sizes",
            "product_addons",
            "product_tags",
            "menu_import_sessions",
            "menu_import_draft_items",
            "media_uploads",
            "promo_banners",
            "push_subscriptions",
            "branch_product_availability",
            "product_branch_station_slots",
            "product_station_assignments",
            "product_routing_readiness",
            "tenant_user_stations",
            "cafe_settings",
            "cafe_payment_settings",
            "tenant_audit_records",
            "refresh_tokens",
            "orders",
            "order_items",
            "order_item_addons",
            "order_number_counters",
            "order_response_misses",
            "order_response_miss_holders",
            "guest_mutes",
            "bills",
            "payments",
            "refund_requests",
            "refund_request_attachments",
            "refund_request_events",
            "receipts",
            "receipt_lines",
            "receipt_payments",
            "receipt_number_counters",
            "wifi_settings",
            "branch_wifi_networks",
            "wifi_packages",
            "branch_wifi_qr",
            "wifi_vouchers",
            "printers",
            "print_routes",
            "print_jobs",
            "print_connectors",
            "inventory_items",
            "inventory_batches",
            "stock_movements",
            "inventory_alerts",
            "attendance_settings",
            "attendance_qr_sessions",
            "attendance_records",
            "attendance_devices",
            "attendance_device_codes",
            "attendance_device_events",
        ];

        [Fact]
        public void EveryErdTable_HasExactlyOneDomainEntity()
        {
            var entityTypes = typeof(TenantUser).Assembly
                .GetTypes()
                .Where(t => t.Namespace == "CafeHub.Domain.Tenants" && t.IsClass && !t.IsAbstract && !t.IsEnum)
                .Where(t => !t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
                .Where(t => t.Name is not nameof(Tenant) and not nameof(TenantDatabase) and not nameof(TenantSchemaUpgradeRun) and not nameof(AiServiceKey) and not nameof(PrinterProfileDefinition) and not nameof(InventoryAlertCondition) and not nameof(InventoryAlertPlan))
                .ToList();

            var entityNames = entityTypes
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();

            var expectedEntityNames = ErdTables
                .Select(table => table switch
                {
                    "tenant_users" => nameof(TenantUser),
                    "tenant_roles" => nameof(TenantRole),
                    "tenant_user_roles" => nameof(TenantUserRole),
                    "tenant_user_claims" => nameof(TenantUserClaim),
                    "tenant_role_claims" => nameof(TenantRoleClaim),
                    "branches" => nameof(Branch),
                    "ai_insight_cards" => nameof(AiInsightCard),
                    "ai_insight_runs" => nameof(AiInsightRun),
                    "branch_tables" => nameof(BranchTable),
                    "stations" => nameof(Station),
                    "menu_categories" => nameof(MenuCategory),
                    "products" => nameof(Product),
                    "product_sizes" => nameof(ProductSize),
                    "product_addons" => nameof(ProductAddon),
                    "product_tags" => nameof(ProductTag),
                    "menu_import_sessions" => nameof(MenuImportSession),
                    "menu_import_draft_items" => nameof(MenuImportDraftItem),
                    "media_uploads" => nameof(MediaUpload),
                    "promo_banners" => nameof(PromoBanner),
                    "branch_product_availability" => nameof(BranchProductAvailability),
                    "product_branch_station_slots" => nameof(ProductBranchStationSlot),
                    "product_station_assignments" => nameof(ProductStationAssignment),
                    "product_routing_readiness" => nameof(ProductRoutingReadiness),
                    "tenant_user_stations" => nameof(TenantUserStation),
                    "cafe_settings" => nameof(CafeSettings),
                    "cafe_payment_settings" => nameof(CafePaymentSettings),
                    "attendance_settings" => nameof(AttendanceSettings),
                    "attendance_qr_sessions" => nameof(AttendanceQrSession),
                    "attendance_records" => nameof(AttendanceRecord),
                    "attendance_devices" => nameof(AttendanceDevice),
                    "attendance_device_codes" => nameof(AttendanceDeviceCode),
                    "attendance_device_events" => nameof(AttendanceDeviceEvent),
                    "tenant_audit_records" => nameof(TenantAuditRecord),
                    "refresh_tokens" => nameof(TenantRefreshToken),
                    "orders" => nameof(Order),
                    "order_items" => nameof(OrderItem),
                    "order_item_addons" => nameof(OrderItemAddon),
                    "order_number_counters" => nameof(OrderNumberCounter),
                    "order_response_misses" => nameof(OrderResponseMiss),
                    "order_response_miss_holders" => nameof(OrderResponseMissHolder),
                    "guest_mutes" => nameof(GuestMute),
                    "bills" => nameof(Bill),
                    "payments" => nameof(Payment),
                    "refund_requests" => nameof(RefundRequest),
                    "refund_request_attachments" => nameof(RefundRequestAttachment),
                    "refund_request_events" => nameof(RefundRequestEvent),
                    "receipts" => nameof(Receipt),
                    "receipt_lines" => nameof(ReceiptLine),
                    "receipt_payments" => nameof(ReceiptPayment),
                    "receipt_number_counters" => nameof(ReceiptNumberCounter),
                    "wifi_settings" => nameof(WifiSettings),
                    "branch_wifi_networks" => nameof(BranchWifiNetwork),
                    "wifi_packages" => nameof(WifiPackage),
                    "branch_wifi_qr" => nameof(BranchWifiQr),
                    "wifi_vouchers" => nameof(WifiVoucher),
                    "printers" => nameof(Printer),
                    "print_routes" => nameof(PrintRoute),
                    "print_jobs" => nameof(PrintJob),
                    "print_connectors" => nameof(PrintConnector),
                    "inventory_items" => nameof(InventoryItem),
                    "inventory_batches" => nameof(InventoryBatch),
                    "stock_movements" => nameof(StockMovement),
                    "inventory_alerts" => nameof(InventoryAlert),
                    "push_subscriptions" => nameof(PushSubscription),
                    _ => throw new InvalidOperationException($"Unknown ERD table: {table}"),
                })
                .OrderBy(n => n)
                .ToList();

            Assert.Equal(expectedEntityNames, entityNames);
        }

        [Fact]
        public void NoDomainType_ReferencesEfCoreOrAspNetCoreIdentity()
        {
            var tenantDomainAssembly = typeof(TenantUser).Assembly;

            var referencedAssemblyNames = tenantDomainAssembly
                .GetReferencedAssemblies()
                .Select(a => a.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            Assert.DoesNotContain("Microsoft.EntityFrameworkCore", referencedAssemblyNames);
            Assert.DoesNotContain("Microsoft.AspNetCore.Identity", referencedAssemblyNames);
        }
    }
}
