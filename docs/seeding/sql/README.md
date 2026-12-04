# CafeHub manual SQL seed

This folder contains a manual, additive SQL seed for the two demo cafes. It is designed for the
local target environment where the application has already provisioned the tenants.

The application remains the source of truth for provisioning. SQL does not create tenant
databases, tenant roles, tenant credentials, plans, or the two demo tenant registrations.

## Target layout

All files target the **local target PostgreSQL cluster** used for Environment B. The verified
setup used `localhost:55433`, but the files contain no host, password, or connection string.

| Database | Purpose |
|---|---|
| `cafehub_sqlgen_target` | Master database |
| `cafehub_tenant_demo_nagma` | Tenant database for `demo-nagma` |
| `cafehub_tenant_demo_qamar` | Tenant database for `demo-qamar` |

Tenant SSL mode used locally: `Disable`.

## Prerequisites

1. The target application has already run its Master migrations.
2. The target Super Admin exists. The verified target used `admin-b@local.test`.
3. Plans `demo-basic` and `demo-pro` exist, each with an active version.
4. Tenants `demo-nagma` and `demo-qamar` exist and are `Active`.
5. Each tenant has a `tenant_databases` row with status `Provisioned`, a valid
   `v1-<tenantIdN>` secret reference, and the tenant schema migration applied.
6. Both tenant databases are on the same local PostgreSQL cluster as the Master database.
7. The operator connects with a local PostgreSQL login that can write to all three databases.
8. Take a backup before the first run.

The scripts abort if any of the above is missing. They do not create or repair provisioning data.

## Files and targets

| File | Target database | Target server/cluster | Writes? |
|---|---|---|---|
| `00_preflight.sql` | `cafehub_sqlgen_target` | local target cluster | No |
| `01_master_seed.sql` | `cafehub_sqlgen_target` | local target cluster | Yes, additive |
| `02_tenant_seed_demo-nagma.sql` | `cafehub_tenant_demo_nagma` | local target cluster | Yes, additive |
| `02_tenant_seed_demo-qamar.sql` | `cafehub_tenant_demo_qamar` | local target cluster | Yes, additive |
| `99_verify.sql` | current database | local target cluster | No |

`99_verify.sql` is run three times: once against the Master database and once against each tenant
database. Each run verifies only the database it is connected to.

## Run order

Use a local PostgreSQL client. The examples use placeholders because no credentials belong in this
folder.

```text
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_sqlgen_target -v ON_ERROR_STOP=1 -f 00_preflight.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_sqlgen_target -v ON_ERROR_STOP=1 -f 01_master_seed.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_tenant_demo_nagma -v ON_ERROR_STOP=1 -f 02_tenant_seed_demo-nagma.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_tenant_demo_qamar -v ON_ERROR_STOP=1 -f 02_tenant_seed_demo-qamar.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_sqlgen_target -v ON_ERROR_STOP=1 -f 99_verify.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_tenant_demo_nagma -v ON_ERROR_STOP=1 -f 99_verify.sql
psql -h <local-host> -p <local-port> -U <local-admin> -d cafehub_tenant_demo_qamar -v ON_ERROR_STOP=1 -f 99_verify.sql
```

`ON_ERROR_STOP=1` is important: it makes the client stop on the first exception.

The expected preflight result is both tenants `READY` and both plans with `active_versions = 1`.

## Expected counts

Counts are for the clean target prepared by the prerequisites. They include the app-provisioned
bootstrap owner and Owner role.

### Master database

| Table | Expected |
|---|---:|
| `plans` | 2 |
| `plan_versions` | 2 |
| `plan_entitlements` | 4 |
| `onboarding_requests` | 4 |
| `tenants` | 2 |
| `tenant_databases` | 2 |
| `subscriptions` | 3 |
| `platform_payment_transactions` | 3 |
| `provisioning_jobs` | 2 |

`01_master_seed.sql` adds only the pending and rejected onboarding examples and the rejected
example's subscription and payment. It reuses the app-created plans and demo tenant registrations.

### Tenant databases

Common counts for both tenants:

| Table | Expected |
|---|---:|
| `tenant_users` | 7 |
| `tenant_roles` | 6 |
| `tenant_user_roles` | 7 |
| `tenant_role_claims` | 55 |
| `tenant_user_claims` | 1 |
| `cafe_settings` | 1 |
| `branches` | 2 |
| `stations` | 4 |
| `branch_tables` | 24 |
| `menu_categories` | 7 |
| `products` | 25 |
| `product_sizes` | 57 |
| `product_addons` | 57 |
| `product_tags` | 41 |
| `branch_product_availability` | 2 |
| `promo_banners` | 3 |
| `menu_import_sessions` | 1 |
| `menu_import_draft_items` | 1 |
| `inventory_items` | 6 |
| `inventory_batches` | 12 |
| `stock_movements` | 16 |
| `inventory_alerts` | 7 |
| `orders` | 210 |
| `order_items` | 210 |
| `order_number_counters` | 14 |
| `refund_requests` | 4 |
| `refund_request_events` | 7 |
| `guest_mutes` | 1 |
| `printers` | 2 |
| `print_routes` | 3 |
| `print_connectors` | 1 |
| `attendance_settings` | 1 |
| `cafe_payment_settings` | 1 |
| `wifi_settings` | 1 |
| `tenant_audit_records` | greater than 0 |

Per-tenant differences:

| Table | Nagma | Qamar |
|---|---:|---:|
| `order_response_misses` | 170 | 158 |
| `order_response_miss_holders` | 680 | 632 |
| `bills` | 4 | 17 |
| `payments` | 6 | 18 |
| `receipts` | 4 | 17 |
| `receipt_lines` | 10 | 23 |
| `receipt_payments` | 5 | 18 |
| `receipt_number_counters` | 2 | 14 |
| `print_jobs` | 4 | 17 |
| `attendance_records` | 14 | 28 |
| `attendance_qr_sessions` | 28 | 0 |
| `attendance_devices` | 0 | 1 |
| `attendance_device_codes` | 0 | 2 |
| `attendance_device_events` | 0 | 56 |
| `branch_wifi_networks` | 2 | 0 |
| `branch_wifi_qr` | 0 | 1 |
| `wifi_packages` | 0 | 2 |
| `wifi_vouchers` | 0 | 40 |

## Conflict handling and reruns

Each data file:

1. Starts with a precondition block for the database name, required tables, migration ID, and
   tenant readiness.
2. Opens one transaction.
3. Loads every seed row into a temporary table.
4. Compares seed rows with existing rows by primary key.
5. Raises an exception if an existing row has the same key but different content.
6. Inserts only rows whose key is not present.

A failed script rolls back the whole transaction, so no partial seed is left behind.

On a second run, every seed row already matches, so inserts are zero. Natural-key conflicts (for
example, the same email or role name with a different ID) are rejected by a precheck or by the
database's unique constraint, and the transaction rolls back.

`01_master_seed.sql` deliberately does **not** create the two demo tenant registrations, their
app-owned subscriptions, their payments, or their provisioning jobs. Those rows belong to the
application provisioning flow.

`02_tenant_seed_*.sql` deliberately does **not** create or overwrite:

- the bootstrap owner created by app provisioning;
- the app-created `Owner` role and its membership;
- the `cafe_settings` row created by app provisioning;
- refresh tokens.

The demo owner row keeps its original password hash. Its `user_name` is suffixed with `-owner`
(for example `demo-nagma-owner`) so it does not collide with the bootstrap owner's slug-based
`user_name`. Login is by email, so this does not change sign-in.

### Guarded settings exception

The tenant schema migrations create three singleton rows with fixed IDs:

- `cafe_payment_settings`
- `wifi_settings`
- `attendance_settings`

The application seed normally updates these rows. These scripts do the same only when the row
still contains its migration default:

- payment settings: offline, no link, no display name, no audit actor;
- WiFi settings: policy `Free`, no audit actor;
- attendance settings: mode `Off`, no audit actor.

If any of those rows has been customized, the script raises an exception and changes nothing.
This is the one approved exception to the otherwise additive rule.

## Confirming existing rows are preserved

Before and after a run, hash a row by primary key:

```sql
SELECT md5(row_to_json(t)::text)
FROM <table> t
WHERE id = '<id>';
```

The verification run used unrelated audit rows. The hashes were identical before and after the
seed and rerun. See `SQL_VERIFICATION.md` for the recorded hashes.

## Demo accounts and passwords

Tenant accounts:

- `owner@demo-nagma.test`, `owner@demo-qamar.test`
- `manager@demo-nagma.test`, `manager@demo-qamar.test`
- `captain@demo-nagma.test`, `captain@demo-qamar.test`
- `cashier@demo-nagma.test`, `cashier@demo-qamar.test`
- `barista@demo-nagma.test`, `barista@demo-qamar.test`
- `head.barista@demo-nagma.test`, `head.barista@demo-qamar.test`

The SQL keeps the Identity password hashes from the generator run. Sign in to these seeded
accounts with the **generator demo password**, not the target onboarding password.

The bootstrap owner created by target onboarding is separate and keeps the target onboarding
password. It remains on the tenant as an extra owner account.

No password or connection string is stored in this folder.

## What this seed does not do

- It does not create databases, roles, credentials, or schema migrations.
- It does not create the two demo tenant registrations.
- It does not reproduce app-owned Master rows such as platform audit records, notification
  attempts, refresh tokens, or the demo tenants' provisioning history.
- It does not update user data, branch data, menu data, order data, or any other seed table.
- It does not delete or truncate anything.
- It does not connect to a remote environment.

`99_verify.sql` uses exact counts. A database with extra unrelated rows will fail its count checks
by design; use the hash check above for the preservation scenario.
