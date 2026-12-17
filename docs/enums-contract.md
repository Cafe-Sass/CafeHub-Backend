# API enum contract

All enums reachable from controller actions use JSON strings. The string value is the exact C# member
name. Integer values are not accepted on input and are never written on output.

Enums with an XML summary in the source code keep that meaning below. Other meanings come from the
existing type and member names only.

| Enum | String values | Meaning |
| --- | --- | --- |
| `ProductRoutingState` | `Assigned`, `Unassigned`, `StationInactive`, `BranchInactive` | Routing state of a menu product to a preparation station in a branch. |
| `SortDirection` | `Asc`, `Desc` | Direction of list sorting: ascending or descending. |
| `TenantMigrationStage` | `Routine`, `Provisioning`, `Task47Finalization`, `Latest` | Tenant schema migration stage selected for a migration run. |
| `SeedStepStatus` | `Created`, `Exists`, `Skipped` | Outcome of a seed step: created new data, found existing data, or skipped the step. |
| `IssuedWifiStatus` | `AwaitingVoucher`, `AwaitingPayment`, `Released` | Release state of an issued Wi-Fi access item. |
| `NotificationAttemptState` | `Pending`, `Sent`, `Failed`, `Abandoned` | Delivery state of a notification attempt. |
| `OnboardingRequestStatus` | `AwaitingPayment`, `PaymentFailed`, `PaidAwaitingReview`, `Approved`, `Rejected`, `Cancelled` | Status of an onboarding request before it is mapped to the public status vocabulary. |
| `PlatformPaymentTransactionStatus` | `Initiated`, `Succeeded`, `Failed` | Status of a platform payment transaction for an onboarding payment. |
| `BillStatus` | `Open`, `Closed` | Whether a bill is still open or already closed. |
| `BranchLifecycleStatus` | `Active`, `Suspended`, `Retired` | The operational status of a branch. Transitions are application-validated; a branch is never physically deleted (logical-deletion policy). |
| `BranchTableStatus` | `Active`, `Inactive` | The operational status of a branch table. Deactivation is a status change; a table is never physically deleted (logical-deletion policy). |
| `InventoryAlertKind` | `LowStock`, `NearExpiry`, `Expired` | Kind of inventory alert: low stock, near expiry, or expired stock. |
| `InventoryAlertState` | `Open`, `Resolved` | Whether an inventory alert is open or resolved. |
| `InventoryItemStatus` | `Active`, `Inactive` | Whether an inventory item is active or inactive. |
| `PaymentStatus` | `Confirmed`, `PendingReview`, `Rejected` | Status of a payment: confirmed, pending review, or rejected. |
| `ProductKind` | `Food`, `Drink` | Kind of menu product: food or drink. |
| `ProductStatus` | `Active`, `Inactive` | Whether a menu product is active or inactive. |
| `RefundRequestStatus` | `Open`, `InReview`, `Approved`, `Rejected` | Status of a refund request: open, in review, approved, or rejected. |
| `StationStatus` | `Active`, `Inactive` | The operational status of a preparation station. Deactivation is a status change; a station is never physically deleted (logical-deletion policy). |
| `StockMovementType` | `Receive`, `Consume`, `Waste`, `Adjust` | Reason for an inventory stock movement: receive, consume, waste, or adjust. |
| `WifiPackageStatus` | `Active`, `Inactive` | Whether a Wi-Fi package is active or inactive. |
| `WifiPolicy` | `Free`, `Paid` | Wi-Fi access policy: free or paid. |

## Public onboarding status vocabulary

`GET /api/v1/onboarding/requests/{id}/status` returns the string field `status` with one of these
values. This is a separate string vocabulary, not an enum type.

| Value | Meaning | Terminal |
| --- | --- | --- |
| `registered` | Registration submitted, awaiting payment. | No |
| `awaiting_review` | Payment received, waiting for review. | No |
| `approved` | Reserved in the vocabulary; the current status mapper does not return it. | No |
| `provisioning` | Tenant provisioning in progress. | No |
| `ready` | Tenant is active, suspended, or terminated. | Yes |
| `rejected` | Request rejected. | Yes |
| `failed` | Payment failed, request cancelled, or provisioning failed. | Yes |
