# SQL verification

Date: 2026-12-04

All work was local. No VPS, MonsterASP, hosted database, or remote environment was accessed.

## Environments

### Generator A

- Isolated local PostgreSQL cluster: port `55432`.
- Master database: `cafehub_sqlgen_master`.
- Tenant databases: `cafehub_tenant_demo_nagma`, `cafehub_tenant_demo_qamar`.
- Created only for generation and export.
- The existing local `cafehub_tenant_demo_nagma` / `cafehub_tenant_demo_qamar` databases on the
  owner's default server were not touched.

### Target B

- Separate isolated local PostgreSQL cluster: port `55433`.
- Master database: `cafehub_sqlgen_target`.
- Different `Provisioning:CredentialMasterKey` from A.
- The owner created both tenants through the application's normal onboarding and provisioning
  flow by hand.
- Seeder was disabled in B. The SQL scripts were the only demo data written to B.

## Baseline

Before any seed script, `00_preflight.sql` reported:

- `demo-nagma` → `Active`, `Provisioned`, schema `20261128205555_AddPromoBanners`, `READY`.
- `demo-qamar` → `Active`, `Provisioned`, schema `20261128205555_AddPromoBanners`, `READY`.
- `demo-basic` and `demo-pro` each had one active version.

The Nagma tenant baseline was measured before seeding:

| Table | Rows |
|---|---:|
| `tenant_users` | 1 |
| `tenant_roles` | 1 |
| `tenant_user_roles` | 1 |
| `cafe_settings` | 1 |
| `tenant_audit_records` | 1 |
| `cafe_payment_settings` | 1 |
| `wifi_settings` | 1 |
| `attendance_settings` | 1 |

No demo branches, menu, inventory, orders, bills, or other demo rows existed. Qamar had the same
bootstrap shape.

## Results

| Test | Result | Evidence |
|---|---|---|
| 00 preflight before seed | Passed | Both tenants `READY`; both plans active. |
| 01 Master seed on clean target | Passed | 2 onboarding examples, 1 subscription, 1 payment. |
| 02 Nagma seed on bootstrap-only tenant | Passed | All counts matched `99_verify.sql`; all FKs consistent. |
| 02 Qamar seed on bootstrap-only tenant | Passed | All counts matched `99_verify.sql`; all FKs consistent. |
| 99 verify, Master | Passed | Exact counts and all FKs consistent. |
| 99 verify, Nagma | Passed | Exact counts and all FKs consistent. |
| 99 verify, Qamar | Passed | Exact counts and all FKs consistent. |
| Run 01 a second time | Passed | `INSERT 0 0` for all three seeded Master tables. |
| Run both 02 files a second time | Passed | `INSERT 0 0`; settings logged “already matches the seed”. |
| Run all files a third time | Passed | Same zero-insert result; 99 passed on all three databases. |
| Unrelated pre-existing rows preserved | Passed | MD5 hashes unchanged across seed and rerun. |
| Master conflict aborts without changing the row | Passed | 01 exited with `Seed conflict in onboarding_requests`; hash unchanged; row restored. |
| Tenant conflict aborts without changing the row | Passed | 02 exited with `Seed conflict in tenant_users`; hash unchanged; row restored. |
| Sign in as seeded owner | Passed | `owner@demo-nagma.test` signed in with the generator demo password. |
| Sign in as seeded staff | Passed | `manager@demo-nagma.test` signed in with the generator demo password. |
| Settings values | Passed | Nagma payment online / WiFi Free / attendance Qr; Qamar payment online / WiFi Paid / attendance Device. |

## Preservation hashes

Unrelated rows were inserted into one audit table per database, hashed, then the seed and a rerun
were executed.

| Database | Row | MD5 before | MD5 after |
|---|---|---|---|
| Master | `platform_audit_records` test row | `4ae2ef9f866e1ab750065eb68679ce34` | `4ae2ef9f866e1ab750065eb68679ce34` |
| Nagma | `tenant_audit_records` test row | `0a9ea7de87d1f4ecff45908982864446` | `0a9ea7de87d1f4ecff45908982864446` |
| Qamar | `tenant_audit_records` test row | `8ea0956501604fd002e44c2b1d2a1ab3` | `8ea0956501604fd002e44c2b1d2a1ab3` |

The synthetic test rows were removed after verification.

## Conflict tests

### Master

- Changed `onboarding_requests.owner_phone_number` for the pending example.
- Ran `01_master_seed.sql`.
- Result: exit code 3, `Seed conflict in onboarding_requests: an existing row has the same key but
  different content`.
- The row hash was unchanged.
- The field was restored to `NULL`.

### Tenant

- Changed `tenant_users.security_stamp` for `manager@demo-nagma.test`.
- Ran `02_tenant_seed_demo-nagma.sql`.
- Result: exit code 3, `Seed conflict in tenant_users: an existing row has the same key but
  different content`.
- The row hash was unchanged.
- The original value was restored.

No write from either failed run survived.

## Sign-in details

The seeded tenant accounts use the Identity password hashes captured from generator A. They sign
in with the **generator demo password**, not the target onboarding password. The password is kept
only in the local-only file outside git.

The target bootstrap owner created by onboarding is a separate account and keeps the target
onboarding password.

## Limitations

- Verified only on isolated local PostgreSQL clusters. No remote run.
- The scripts hard-code the target database names `cafehub_sqlgen_target`,
  `cafehub_tenant_demo_nagma`, and `cafehub_tenant_demo_qamar`.
- `01_master_seed.sql` expects the target Super Admin `admin-b@local.test`.
- The demo owner's `user_name` is suffixed with `-owner` to avoid the bootstrap owner's
  slug-based `user_name`; login is by email.
- `99_verify.sql` uses exact counts, so a database with extra unrelated rows will fail its count
  checks by design.
- The two demo tenant registrations and their app-owned Master rows remain owned by the
  application provisioning flow.
- The three migration singleton settings rows are updated only from their known defaults; any
  customization causes an abort.

No remote environment was accessed.
