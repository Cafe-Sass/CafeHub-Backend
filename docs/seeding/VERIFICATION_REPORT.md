# Verification report

All verification was done against an isolated local PostgreSQL database. No hosted database,
VPS, MonsterASP environment, or remote service was accessed.

## 1. Environment

| Item | Value |
|---|---|
| OS / shell | Windows, PowerShell |
| Runtime | .NET 10 |
| Database | Local PostgreSQL 18 |
| Master DB | `cafehub_seedtest_master` (created for this verification) |
| Tenant DBs | `cafehub_tenant_demo_nagma`, `cafehub_tenant_demo_qamar` (did not exist before) |
| API | `http://127.0.0.1:5088`, `ASPNETCORE_ENVIRONMENT=Development` |
| Providers | `Ai:MenuImport:Provider=Fake`, mock payments, logging notifications |
| Seed config | `Seed:Enabled=true`, `Seed:DemoPassword=SeedDemo@2026!` (local only) |

The Master database was created fresh for the clean run, all Master migrations were applied,
and the two tenant databases were created by the seed's normal provisioning flow.

## 2. Build and tests

| Check | Command | Result |
|---|---|---|
| Release build | `dotnet build src\CafeHub.WebApi\CafeHub.WebApi.csproj -c Release` | 0 errors |
| Unit tests | `dotnet test tests\CafeHub.UnitTests\CafeHub.UnitTests.csproj -c Release` | **4196 passed, 21 skipped, 0 failed** (4217 total) |

The seeding-focused subset also passed (218 passed, 1 skipped), including the new refund-resume
and audit-snapshot tests.

## 3. Clean run 1 (fresh databases)

`POST /api/v1/admin/dev/seed` → **HTTP 200**.

Every step reported `Created` (`SeedStepStatus.Created = 0`):

```
platform-plans=0
platform-onboarding-requests=0
cafe-foundation=0
cafe-stations-and-tables=0
cafe-settings=0
cafe-menu=0
cafe-inventory=0
cafe-banners=0
cafe-orders-history=0
cafe-operations-history=0
```

Log: `Seed run finished with 10 created, 0 existing, and 0 skipped step(s)` (per-step Created
for both cafes). Snapshot saved as `clean-a.json`.

## 4. Idempotency — clean run 2

`POST /api/v1/admin/dev/seed` again on the completed dataset → **HTTP 200**.

Every step reported `Exists` (`SeedStepStatus.Exists = 1`):

```
platform-plans=1
platform-onboarding-requests=1
cafe-foundation=1
cafe-stations-and-tables=1
cafe-settings=1
cafe-menu=1
cafe-inventory=1
cafe-banners=1
cafe-orders-history=1
cafe-operations-history=1
```

Snapshot saved as `clean-b.json` and compared to `clean-a.json` using row counts plus an MD5
content hash of every row in **every table of all three databases**:

```
cafehub_seedtest_master diffs: 0
cafehub_tenant_demo_nagma diffs: 0
cafehub_tenant_demo_qamar diffs: 0
```

This proves the second run created no rows, changed no row, and duplicated no history.

## 5. Conflict handling

A conflict was forced by setting `owner@demo-nagma.test` from `Approved` to `Rejected` in the
isolated Master DB (an unreachable demo target state), then running the seed.

Result:

- `POST /api/v1/admin/dev/seed` → **HTTP 500**
- Response code: `Seed.StepFailed`
- Response detail:
  `The seed step 'platform-onboarding-requests' failed: The demo onboarding request for
  'owner@demo-nagma.test' is in state Rejected and cannot reach the demo target state without
  deleting data.`
- Log: `Seed step platform-onboarding-requests failed at sequence 2 with
  Seed.RequestStateConflict; later steps were not run.`
- The conflicting row was **unchanged** (same `onboarding_status` and `updated_at`).
- Snapshot diff vs `clean-b.json`: only `onboarding_requests` differed (our deliberate change);
  both tenant databases showed **no** changed tables.

The row was restored, and a rerun returned HTTP 200 with all steps `Exists`. The full snapshot
was then **identical** to `clean-b.json` in all three databases.

## 6. Existing-data preservation (sentinel test)

To prove the seed preserves pre-existing unrelated rows, two sentinel rows were inserted into
the isolated databases before a run:

- Master `plans` row `sentinel-preserve` ("Sentinel Pre-existing Plan").
- Nagma `branches` row "Sentinel Existing Branch".

Row content MD5 before the run:

```
plan     beeafbadd1ae643940d930c043e2e4dd
branch   a87ffa7111b7908f05aa77f11569afff
```

After a full seed run (HTTP 200, all steps `Exists`), the hashes were **identical**. A full
snapshot diff showed only the two sentinel rows were present versus `clean-b.json`; no other
table changed. After deleting the sentinels, the databases were again **identical** to the
clean baseline in all three databases.

## 7. Failure and rollback

- Unit tests (all passing) cover rollback directly:
  - `AFailureInsideACafeRollsBackOnlyThatCafe`
  - `AFailureInTheSecondCafeKeepsTheFirstCafeCommitted`
  - `ARerunAfterAFailureConvergesToTheUninterruptedState`
- A real failed run during this work (before the fixes) logged:
  `Seed step cafe-operations-history failed for demo-nagma at sequence 8 ... its tenant data
  was rolled back and later cafes were not run.`
- `SeedRunner` calls `RollbackAsync` on a tenant step failure and does not commit that cafe.

## 8. Seeded-data correctness

Counts match the design in `DATASET_DESIGN.md`, including:

- 2 plans, 4 onboarding requests, 2 tenants, 2 provisioning jobs.
- 2 cafes × (2 branches, 24 tables, 4 stations, 25 products, 6 inventory items, 3 banners).
- 210 orders and 210 order items per cafe.
- nagma: 4 bills, 6 payments, 4 refunds, 4 print jobs, 14 attendance records.
- qamar: 17 bills, 18 payments, 4 refunds, 17 print jobs, 28 attendance records, 40 WiFi vouchers.
- 18 platform audit records; 166 (nagma) and 196 (qamar) tenant audit records.

## 9. Evidence artifacts

Local temporary artifacts (outside the repo) from the run:

| File | Content |
|---|---|
| `clean-a.json` | Snapshot after clean run 1 |
| `clean-b.json` | Snapshot after clean run 2 (identical to `clean-a.json`) |
| `conflict-response.json` | HTTP 500 conflict response body |
| `conflict-snapshot.json` | Snapshot during the forced conflict |
| `sentinel-snapshot.json` | Snapshot with sentinel rows |
| `final.json` | Snapshot after conflict restore / sentinel cleanup (identical to `clean-b.json`) |
| `endpoints.txt` | Generated 210-route inventory |
| `seed-api-clean.log` | API log for the clean run and conflict test |

Snapshots are generated by `snapshot-db.ps1`, which lists all public tables, their row counts,
and an MD5 content hash per table.

## 10. Limitations of this verification

- Only the isolated local PostgreSQL instance was used. VPS/hosted behaviour is covered by the
  manual runbook, not by an executed remote run.
- The three tenant databases were created by the seed's own provisioning worker; provisioning
  timing can vary on a slower host.
- Runtime-generated references (table QR codes, guest order/bill/refund references, WiFi
  vouchers, connector/device keys) must be read from the run response; they are not asserted to
  be stable across a database reset.
- The sentinel preservation test used one Master table and one tenant table; the goal was to
  prove no unrelated row is touched, not to snapshot every possible pre-existing schema.
