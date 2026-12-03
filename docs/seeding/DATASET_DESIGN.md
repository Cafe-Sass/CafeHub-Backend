# Dataset design

The dataset is produced by the existing development seed. This document describes exactly what
it contains so tests and demo scripts can depend on it. Counts are from the verified clean run
on 2026-12-03 (see `VERIFICATION_REPORT.md`).

## 1. Cafes

| Slug | Name | Plan | Branches | Staff |
|---|---|---|---|---|
| `demo-nagma` | قهوة نجمة | `demo-basic` (299 EGP/month) | `الفرع الرئيسي`, `فرع الكورنيش` | owner + 5 staff |
| `demo-qamar` | قهوة قمر | `demo-pro` (599 EGP/month) | `الفرع الرئيسي`, `فرع المول` | owner + 5 staff |

Each cafe has 5 custom roles (`Manager`, `Captain`, `Cashier`, `Barista`, `Head of Barista`),
`Bar` and `Kitchen` stations per branch, and 12 tables per branch with QR codes (24 per cafe).

### Why two cafes

- `demo-nagma` exercises Free WiFi, QR attendance, and the main operational history.
- `demo-qamar` exercises Paid WiFi with vouchers, device attendance, and the WiFi-only order
  flow.

The pair also proves the seed is not accidentally single-tenant.

## 2. Platform data

| Entity | Count | Notes |
|---|---|---|
| `plans` | 2 | `demo-basic`, `demo-pro` |
| `plan_versions` | 2 | one active version per plan |
| `plan_entitlements` | 4 | `max_tables` / `max_staff` per plan |
| `onboarding_requests` | 4 | 2 approved demo cafes, 1 pending example, 1 rejected example |
| `tenants` | 2 | one per approved demo cafe |
| `subscriptions` | 3 | 2 demo cafes + the pending/rejected flow record |
| `provisioning_jobs` | 2 | one per demo cafe |
| `platform_payment_transactions` | 3 | simulated payments |
| `tenant_databases` | 2 | `cafehub_tenant_demo_nagma`, `cafehub_tenant_demo_qamar` |

Onboarding examples:

| Email | Slug | Target state |
|---|---|---|
| `owner@demo-nagma.test` | `demo-nagma` | `Approved` |
| `owner@demo-qamar.test` | `demo-qamar` | `Approved` |
| `pending@demo-cafehub.test` | `demo-pending` | `AwaitingPayment` |
| `rejected@demo-cafehub.test` | `demo-rejected` | `Rejected` |

## 3. Menu (per cafe)

| Entity | Count |
|---|---|
| `menu_categories` | 7 (2 top level, 5 child) |
| `products` | 25 |
| `product_sizes` | 57 |
| `product_addons` | 57 |
| `product_tags` | 41 |
| `branch_product_availability` | 2 (unavailable products in one branch) |
| `promo_banners` | 3 (active, scheduled, expired) |
| `menu_import_sessions` | 1 |
| `menu_import_draft_items` | 1 |

Categories: `Drinks` (`Hot Coffee`, `Cold Coffee`, `Tea`) and `Food` (`Sandwiches`, `Desserts`).
Products cover hot/cold drinks and food, with Small/Medium/Large drink sizes priced at 1×, 1.25×,
and 1.5× the base price, and food add-ons such as `Extra Cheese`.

## 4. Inventory (per cafe)

| Entity | Count |
|---|---|
| `inventory_items` | 6 (`beans`, `milk`, `sugar`, `cups`, `chocolate`, `croissant`) |
| `inventory_batches` | 12 (2 per item) |
| `stock_movements` | 16 |
| `inventory_alerts` | 7 |

Items include near-expiry batches and items below the low-stock threshold so alert and
consumption screens have data.

## 5. Orders and bills

| Entity | nagma | qamar | Notes |
|---|---|---|---|
| `orders` | 210 | 210 | 15/day × 14 days |
| `order_items` | 210 | 210 | one line per order |
| `order_number_counters` | 14 | 14 | one per history day |
| `order_response_misses` | 170 | 158 | rejected/expired miss tracking |
| `bills` | 4 | 17 | closed and open mix |
| `payments` | 6 | 18 | cash, confirmed InstaPay, pending/rejected proofs |
| `receipts` | 4 | 17 | produced by bill close |
| `receipt_lines` | 10 | 23 | |
| `receipt_payments` | 5 | 18 | |

Order mix includes accepted guest orders, assisted captain orders, rejected orders, expired
orders, and (Qamar only) WiFi-only orders. History is spread over the last 14 days on the seed
clock.

## 6. Operations

| Entity | nagma | qamar | Notes |
|---|---|---|---|
| `refund_requests` | 4 | 4 | `Open`, `InReview`, `Approved`, `Rejected` |
| `refund_request_events` | 7 | 7 | status transitions |
| `guest_mutes` | 1 | 1 | active demo mute |
| `printers` | 2 | 2 | |
| `print_routes` | 3 | 3 | |
| `print_connectors` | 1 | 1 | creation-only key returned once |
| `print_jobs` | 4 | 17 | `Succeeded`, `Failed`/queued-with-error, `Queued` |
| `attendance_settings` | 1 | 1 | |
| `attendance_records` | 14 | 28 | QR (nagma) vs device (qamar) |
| `attendance_qr_sessions` | 28 | — | nagma QR attendance |
| `attendance_devices` | — | 1 | qamar device attendance |
| `attendance_device_codes` | — | 2 | |
| `attendance_device_events` | — | 56 | |
| `wifi_settings` | 1 | 1 | |
| `branch_wifi_networks` | 2 | — | nagma free WiFi |
| `branch_wifi_qr` | — | 1 | qamar paid WiFi |
| `wifi_packages` | — | 2 | qamar |
| `wifi_vouchers` | — | 40 | qamar |

## 7. Audit trail

| Database | `platform_audit_records` / `tenant_audit_records` |
|---|---|
| `cafehub_seedtest_master` | 18 platform audit records |
| `cafehub_tenant_demo_nagma` | 166 tenant audit records |
| `cafehub_tenant_demo_qamar` | 196 tenant audit records |

Audit rows are written by the normal commands, not by the seed directly. The new
`refund_requests` snapshot allow-list keeps refund transitions auditable.

## 8. Deterministic identifiers

Stable identifiers safe to reference from Postman/HTTP files:

- Plan keys: `demo-basic`, `demo-pro`.
- Cafe slugs: `demo-nagma`, `demo-qamar`.
- Owner emails: `owner@demo-nagma.test`, `owner@demo-qamar.test`.
- Onboarding example slugs: `demo-pending`, `demo-rejected`.
- Branch names, role names, staff emails, table numbers (1–12 per branch), product names,
  inventory item keys, banner titles, and printer/station names are fixed by `SeedDemoData`,
  `SeedMenuData`, and `SeedInventoryData`.

Runtime-generated values (public order/bill/refund references, table QR codes, WiFi voucher
codes, connector keys, device keys) are returned by the seed response `summary` and, where
applicable, in `secrets[]`. Do not hard-code those; read them from the run response or the API.

## 9. What is intentionally not included

No real customer data, no real payment credentials, no production media, and no third-party
accounts. Payments, menu extraction, notifications, insights, and discovery use deterministic
mock/fake/None providers.
