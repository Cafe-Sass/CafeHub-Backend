# Seeding audit

This audit covers the existing development seed before any change. It records what already
worked, what blocked a clean end-to-end run, and what was fixed. The goal was an additive
Demo & Testing Dataset, not a new seeding framework.

## 1. What already exists

CafeHub already ships a complete, opt-in development seed:

- Endpoint: `POST /api/v1/admin/dev/seed`, Super Admin only.
- Summary: `GET /api/v1/admin/dev/seed/summary` (returns the stored last run only).
- Composition root: `src/CafeHub.Application/Seeding/`.
- Guard: `SeedGuard` refuses the run when `Seed:Enabled` is false, in `Production` without
  `Seed:AllowInProduction`, or when the Master host is not in `Seed:AllowedDatabaseHosts`.
- Data definitions: `SeedDemoData`, `SeedMenuData`, `SeedInventoryData`.
- Execution: `SeedRunner` runs two platform steps, then per-cafe tenant steps inside one
  transaction per cafe, and records a `SeedRunResponse` summary.

The seed creates data through the normal application commands and queries (plans, onboarding,
approval, provisioning, tenant commands). It does not insert rows directly.

### Step pipeline (16 operations)

| # | Step | Scope |
|---|---|---|
| 1 | `platform-plans` | Master |
| 2 | `platform-onboarding-requests` | Master |
| 3 | `cafe-foundation` | Tenant (per cafe) |
| 4 | `cafe-stations-and-tables` | Tenant |
| 5 | `cafe-settings` | Tenant |
| 6 | `cafe-menu` | Tenant |
| 7 | `cafe-inventory` | Tenant |
| 8 | `cafe-banners` | Tenant |
| 9 | `cafe-orders-history` | Tenant |
| 10 | `cafe-operations-history` | Tenant |

Steps 3–10 run for `demo-nagma` first, then `demo-qamar`. Each cafe runs in a single tenant
transaction. A failure rolls back that cafe and stops later cafes.

## 2. Safety model found

- Additive: no step deletes or truncates. Existing rows are matched by natural key and reused.
- Outcomes: `Created`, `Exists`, or `Skipped` with a reason.
- Conflict: demo onboarding requests in an unreachable state stop the run with
  `Seed.RequestStateConflict` instead of mutating the row.
- Rollback: `SeedRunner` calls `RollbackAsync` when a tenant step fails, and the log states
  that the tenant data was rolled back and later cafes were not run.
- Secrets: the demo password and creation-only connector/device keys appear only in the run
  response, not in logs.
- Guard: production and non-allow-listed database hosts are refused.

## 3. Blockers found and fixed

All three were real failures on a clean local run. Each fix is minimal and covered by a test
where the code allowed it.

### 3.1 Bill close reason missing (`SeedOrdersHistoryStep`)

`SeedOrdersHistoryStep.CloseAsync` sent `CloseBillCommand` without `Reason`, so closing the
demo bill failed validation and the run stopped.

- Fix: pass `Reason = Bill.AutomaticCloseReason`.
- Test: `SeedOrdersHistoryTests` asserts the close command carries the automatic reason via
  `FakeHistorySender.CloseBillCommands`.
- File: `src/CafeHub.Application/Seeding/SeedOrdersHistoryStep.cs`.

### 3.2 Refund snapshot rejected by the audit writer (`TenantAuditSnapshotSerializer`)

Advancing a refund request wrote a tenant audit snapshot, but `refund_requests` had no
allow-list entry. The audit writer rejected the unsupported snapshot target.

- Fix: add `refund_requests` with `status` and `assigned_user_id`.
- Test: `TenantAuditWriterTests.WriteAsync_CapturesRefundRequestStatusAndAssignmentSnapshots`.
- File: `src/CafeHub.Infrastructure/Audit/TenantAuditSnapshotSerializer.cs`.

### 3.3 Guest mute queries could not be translated (`GuestMuteStore`)

`FindActiveAsync`, `FindAsync`, and `ListAsync` projected to a DTO before filtering/ordering,
and the resulting LINQ could not be translated to SQL. The operations step failed when it read
guest mutes.

- Fix: filter and order on entities, then project.
- Test: covered by the existing guest-mute tests and the seeding run; no new test was needed
  because the change restores the intended query shape.
- File: `src/CafeHub.Infrastructure/Guests/GuestMuteStore.cs`.

### 3.4 Second-run refund conflict (`SeedOperationsHistoryStep`)

The first run advanced each demo refund to its target status. A second run re-submitted the
same idempotency key, found the request already at a terminal status, and still tried to
advance it again (for example `Approved → InReview`), producing `RefundRequests.StatusConflict`
and a failed run.

- Fix: only advance a request when its current status is `Open`; otherwise treat it as done.
  The rule is isolated in `ShouldAdvanceRefund` for testing.
- Test: `SeedOperationalHistoryTests.ARerunOnlyAdvancesRefundsThatAreStillOpen`.
- File: `src/CafeHub.Application/Seeding/SeedOperationsHistoryStep.cs`.

### 3.5 Print failure state on resume (`SeedOperationsHistoryStep`)

`EnsurePrintJobsAsync` treated "succeeded and failed jobs exist" as done, but a failed report
returns the job to `Queued` with `last_error_code=PaperOut` until `MaxAttempts`. On resume the
step could re-claim the same job or skip the demo failure.

- Fix: count a queued job that already carries the demo failure code as the demo failure, and
  never re-claim it.
- Test: `TheSeedUsesASupportedPrintFailureCode` plus the two-run integration proof.
- File: `src/CafeHub.Application/Seeding/SeedOperationsHistoryStep.cs`.

## 4. Verification coverage found

| Area | Evidence |
|---|---|
| Plans, onboarding, cafes, branches, staff, tables | `SeedFoundationPipelineTests`, `SeedScopeAndResumeTests` |
| Atomic tenant transaction and rollback | `SeedAtomicCafeTests` (`AFailureInsideACafeRollsBackOnlyThatCafe`, `AFailureInTheSecondCafeKeepsTheFirstCafeCommitted`, `ARerunAfterAFailureConvergesToTheUninterruptedState`) |
| Order/history statuses | `SeedOrdersHistoryTests` |
| Operations history | `SeedOperationalHistoryTests` |
| Guard and options | `SeedGuardTests`, `SeedOptionsBinderTests` |
| Tenant schema guard | `SeedTenantSchemaGuardTests` |
| Audit snapshots | `TenantAuditWriterTests` |

## 5. Audit result

The existing seed is the right mechanism. It already provides the dataset, the safety model,
and the idempotency model the task asks for. Only four small root-cause defects blocked it.
No seeding framework, option, or parallel approach was added.
