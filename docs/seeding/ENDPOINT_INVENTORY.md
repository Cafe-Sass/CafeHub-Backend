# Endpoint inventory

Inventory of HTTP endpoints in `src/CafeHub.WebApi/Controllers` at this commit. The full
machine-generated list is 210 routes. This document groups the ones the seeded dataset is meant
to exercise and explains how to regenerate the complete list.

## 1. Full inventory

The complete list was generated from the controller attributes:

| Group | Routes |
|---|---|
| Admin | 18 |
| Onboarding | 3 |
| Tenant (staff) | 154 |
| Guest | 19 |
| Attendance / connector | 16 |
| **Total** | **210** |

To regenerate:

```powershell
Get-ChildItem src\CafeHub.WebApi\Controllers -Filter *Controller.cs | ForEach-Object {
  $f = $_; $route = (Select-String -Path $f.FullName -Pattern '\[Route\("([^"]+)"\)\]' |
    Select-Object -First 1).Matches.Groups[1].Value
  Select-String -Path $f.FullName -Pattern '\[Http(Get|Post|Put|Patch|Delete)(\("([^"]*)"\))?\]' |
    ForEach-Object { $m = $_.Matches[0]; "$($m.Groups[1].Value.ToUpper()) $route/$($m.Groups[3].Value)" }
}
```

## 2. Seed entry points

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/v1/admin/auth/login` | Super Admin token for the seed call |
| POST | `/api/v1/admin/dev/seed` | Run the seed |
| GET | `/api/v1/admin/dev/seed/summary` | Last stored run summary |

Both seed endpoints require a Super Admin bearer token and return 404 when `Seed:Enabled` is
false.

## 3. Platform / admin routes

| Method | Route | Seeded data it covers |
|---|---|---|
| GET | `/api/v1/admin/me` | Admin identity |
| GET | `/api/v1/admin/plans` | `demo-basic`, `demo-pro` |
| GET | `/api/v1/admin/plans/{planId:guid}` | Plan + versions |
| POST | `/api/v1/admin/plans` | Additive plan creation |
| POST | `/api/v1/admin/plans/{planId:guid}/versions` | Additive version creation |
| GET | `/api/v1/admin/onboarding-requests` | 4 example requests |
| GET | `/api/v1/admin/onboarding-requests/{id:guid}` | Request detail |
| POST | `/api/v1/admin/onboarding-requests/{id:guid}/approve` | Approval flow |
| POST | `/api/v1/admin/onboarding-requests/{id:guid}/reject` | Rejection flow |
| GET | `/api/v1/admin/tenants/{tenantId:guid}/subscription` | Demo subscriptions |
| GET | `/api/v1/admin/tenants/{tenantId:guid}/subscription/history` | History |
| GET | `/api/v1/admin/notifications` | Notification attempts |
| POST | `/api/v1/admin/tenants/{tenantId:guid}/schema-upgrades` | Tenant schema guard |

## 4. Tenant staff routes most used by the dataset

### Orders and bills (nagma + qamar)

- `GET /t/{slug}/api/v1/orders`
- `GET /t/{slug}/api/v1/orders/{orderId:guid}`
- `POST /t/{slug}/api/v1/orders/{orderId:guid}/accept`
- `POST /t/{slug}/api/v1/orders/{orderId:guid}/reject`
- `POST /t/{slug}/api/v1/orders/assisted`
- `GET /t/{slug}/api/v1/orders/missed-summary`
- `GET /t/{slug}/api/v1/bills`
- `GET /t/{slug}/api/v1/bills/{billId:guid}`
- `POST /t/{slug}/api/v1/bills/{billId:guid}/payments/cash`
- `GET /t/{slug}/api/v1/bills/{billId:guid}/receipt`

### Refunds, payments, mutes

- `GET /t/{slug}/api/v1/payments`
- `POST /t/{slug}/api/v1/payments/{paymentId:guid}/confirm`
- `POST /t/{slug}/api/v1/payments/{paymentId:guid}/reject`
- `GET /t/{slug}/api/v1/payments/{paymentId:guid}/proof`
- `GET /t/{slug}/api/v1/refund-requests`
- `GET /t/{slug}/api/v1/refund-requests/{refundRequestId:guid}`
- `POST /t/{slug}/api/v1/refund-requests/{refundRequestId:guid}/status`
- `GET /t/{slug}/api/v1/guest-mutes`
- `POST /t/{slug}/api/v1/guest-mutes`
- `POST /t/{slug}/api/v1/guest-mutes/{muteId:guid}/lift`

### Menu, inventory, tables

- `GET /t/{slug}/api/v1/menu/categories`
- `GET /t/{slug}/api/v1/menu/products`
- `GET /t/{slug}/api/v1/inventory`
- `GET /t/{slug}/api/v1/inventory/stock`
- `GET /t/{slug}/api/v1/inventory/alerts`
- `GET /t/{slug}/api/v1/inventory/movements`
- `GET /t/{slug}/api/v1/branches`
- `GET /t/{slug}/api/v1/branches/{branchId:guid}/tables`
- `GET /t/{slug}/api/v1/branches/{branchId:guid}/wifi/qr`

### Printing and attendance

- `GET /t/{slug}/api/v1/branches/{branchId:guid}/printers`
- `GET /t/{slug}/api/v1/branches/{branchId:guid}/print-jobs`
- `POST /t/{slug}/api/v1/connector/print-jobs/claim`
- `POST /t/{slug}/api/v1/connector/print-jobs/{jobId:guid}/succeed`
- `POST /t/{slug}/api/v1/connector/print-jobs/{jobId:guid}/fail`
- `GET /t/{slug}/api/v1/attendance`
- `GET /t/{slug}/api/v1/attendance/history`
- `POST /t/{slug}/api/v1/attendance/scan`
- `GET /t/{slug}/api/v1/attendance/devices`
- `POST /t/{slug}/api/v1/connector/attendance/events`

### Dashboard, insights, staff

- `GET /t/{slug}/api/v1/dashboard`
- `GET /t/{slug}/api/v1/dashboard/leakage`
- `GET /t/{slug}/api/v1/insights`
- `GET /t/{slug}/api/v1/me`
- `GET /t/{slug}/api/v1/staff`
- `GET /t/{slug}/api/v1/roles`

## 5. Guest routes

- `GET /t/{slug}/api/v1/guest/qr/{**code}` — resolve table/WiFi QR
- `GET /t/{slug}/api/v1/guest/qr/{code}/menu`
- `GET /t/{slug}/api/v1/guest/qr/{code}/banners`
- `POST /t/{slug}/api/v1/guest/qr/{code}/discovery`
- `GET /t/{slug}/api/v1/guest/qr/{code}/payment-options`
- `POST /t/{slug}/api/v1/guest/orders`
- `GET /t/{slug}/api/v1/guest/orders/{publicReference}`
- `GET /t/{slug}/api/v1/guest/bills/{billReference}/payments`
- `POST /t/{slug}/api/v1/guest/bills/{billReference}/payment-proofs`
- `POST /t/{slug}/api/v1/guest/bills/{billReference}/refund-requests`
- `GET /t/{slug}/api/v1/guest/refund-requests/{publicReference}`
- `GET /t/{slug}/api/v1/guest/receipts/{billReference}`
- `POST /t/{slug}/api/v1/guest/wifi/{code}/orders`
- `GET /t/{slug}/api/v1/guest/wifi/{code}`

## 6. Onboarding routes

- `POST /api/v1/onboarding/requests`
- `POST /api/v1/onboarding/requests/{id}/payments`
- `GET /api/v1/onboarding/requests/{id}/status`

## 7. Notes for Postman

- Tenant routes require the tenant host or the `/t/{slug}` prefix and a staff bearer token.
- Guest routes need no staff token, but need a valid table/WiFi QR code.
- Read runtime references (table QR codes, guest order/bill/refund references, WiFi vouchers,
  connector/device keys) from the seed response summary or the relevant list endpoint.
- `docs/seed-requests.http` contains ready-to-run examples for the main flows.
