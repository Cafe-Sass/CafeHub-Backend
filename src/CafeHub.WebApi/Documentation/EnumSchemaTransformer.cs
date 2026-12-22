using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CafeHub.WebApi.Documentation
{
    /// <summary>
    /// Publishes every enum schema as a string schema whose allowed values are the exact member names
    /// written by the JSON serializer. Descriptions use only meanings that the source code already
    /// carries; enums without an XML summary keep a neutral description that lists the member names.
    /// </summary>
    public sealed class EnumSchemaTransformer : IOpenApiSchemaTransformer
    {
        private static readonly IReadOnlyDictionary<Type, string> KnownDescriptions =
            new Dictionary<Type, string>
            {
                [typeof(CafeHub.Application.Menu.DTOs.ProductRoutingState)] =
                    "Routing state of a menu product to a preparation station in a branch.",
                [typeof(CafeHub.Application.Pagination.SortDirection)] =
                    "Direction of list sorting: ascending or descending.",
                [typeof(CafeHub.Application.Provisioning.TenantMigrationStage)] =
                    "Tenant schema migration stage selected for a migration run.",
                [typeof(CafeHub.Application.Seeding.SeedStepStatus)] =
                    "Outcome of a seed step: created new data, found existing data, or skipped the step.",
                [typeof(CafeHub.Application.Wifi.IssuedWifiStatus)] =
                    "Release state of an issued Wi-Fi access item.",
                [typeof(CafeHub.Domain.Notifications.NotificationAttemptState)] =
                    "Delivery state of a notification attempt.",
                [typeof(CafeHub.Domain.Onboarding.OnboardingRequestStatus)] =
                    "Status of an onboarding request before it is mapped to the public status vocabulary.",
                [typeof(CafeHub.Domain.Subscriptions.PlatformPaymentTransactionStatus)] =
                    "Status of a platform payment transaction for an onboarding payment.",
                [typeof(CafeHub.Domain.Tenants.BillStatus)] =
                    "Whether a bill is still open or already closed.",
                [typeof(CafeHub.Domain.Tenants.BranchLifecycleStatus)] =
                    "The operational status of a branch. Transitions are application-validated; a branch is never physically deleted (logical-deletion policy).",
                [typeof(CafeHub.Domain.Tenants.BranchTableStatus)] =
                    "The operational status of a branch table. Deactivation is a status change; a table is never physically deleted (logical-deletion policy).",
                [typeof(CafeHub.Domain.Tenants.InventoryAlertKind)] =
                    "Kind of inventory alert: low stock, near expiry, or expired stock.",
                [typeof(CafeHub.Domain.Tenants.InventoryAlertState)] =
                    "Whether an inventory alert is open or resolved.",
                [typeof(CafeHub.Domain.Tenants.InventoryItemStatus)] =
                    "Whether an inventory item is active or inactive.",
                [typeof(CafeHub.Domain.Tenants.PaymentStatus)] =
                    "Status of a payment: confirmed, pending review, or rejected.",
                [typeof(CafeHub.Domain.Tenants.ProductKind)] =
                    "Kind of menu product: food or drink.",
                [typeof(CafeHub.Domain.Tenants.ProductStatus)] =
                    "Whether a menu product is active or inactive.",
                [typeof(CafeHub.Domain.Tenants.RefundRequestStatus)] =
                    "Status of a refund request: open, in review, approved, or rejected.",
                [typeof(CafeHub.Domain.Tenants.StationStatus)] =
                    "The operational status of a preparation station. Deactivation is a status change; a station is never physically deleted (logical-deletion policy).",
                [typeof(CafeHub.Domain.Tenants.StockMovementType)] =
                    "Reason for an inventory stock movement: receive, consume, waste, or adjust.",
                [typeof(CafeHub.Domain.Tenants.WifiPackageStatus)] =
                    "Whether a Wi-Fi package is active or inactive.",
                [typeof(CafeHub.Domain.Tenants.WifiPolicy)] =
                    "Wi-Fi access policy: free or paid.",
                [typeof(CafeHub.Domain.Tenants.TenantAuditRecordKind)] =
                    "The kind of actor that wrote a tenant audit record: an authenticated person or the system (for example the provisioning seed). Owner versus staff is not stored redundantly; it is derived through the actor user and TenantUserKind.",
                [typeof(CafeHub.Domain.Tenants.TenantUserKind)] =
                    "The kind of tenant user account: the seeded cafe owner versus staff accounts. Role claims remain the authoritative authorization input.",
            };

        public Task TransformAsync(
            OpenApiSchema schema,
            OpenApiSchemaTransformerContext context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(schema);

            if (context is null)
            {
                return Task.CompletedTask;
            }

            var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
            if (!type.IsEnum)
            {
                return Task.CompletedTask;
            }

            var names = Enum.GetNames(type);
            schema.Type = JsonSchemaType.String;
            schema.Format = null;
            schema.Enum = names.Select(name => (JsonNode)JsonValue.Create(name)!).ToList();
            schema.Description = CreateDescription(type, names);

            return Task.CompletedTask;
        }

        private static string CreateDescription(Type type, IReadOnlyList<string> names)
        {
            var members = string.Join(", ", names);
            return KnownDescriptions.TryGetValue(type, out var known)
                ? $"{known} Members: {members}."
                : $"{type.Name} string enum. Members: {members}.";
        }
    }
}
