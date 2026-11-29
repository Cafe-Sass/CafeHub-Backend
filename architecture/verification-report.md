# Verification report

Story CFMD-494 (BE - Release Hardening), Epic CFMD-361.

This report supersedes the Story CFMD-353 report of 2026-11-03. Every result below was produced by a real run recorded in this delivery, or is **Not Run** with the reason. No check is marked Passed on the strength of an earlier run, an assumption, or a CI status that was not inspected.

## Release gate scenario results

The scenarios are the release gate list of section 14 of the product requirements. Each row records its own status, the reason, and the evidence reference. `Not Run` means the check needs a real PostgreSQL instance, a running host, or physical hardware, none of which this agent environment has; the owner must run those in the agreed test environment.

| # | Scenario | Status | Reason | Evidence |
|---|---|---|---|---|
| 1 | Owner registration requires plan selection and an initial payment attempt | Not Run | Needs a running host and PostgreSQL; onboarding is not executed end to end here. | — |
| 2 | A duplicate public registration for an existing onboarding request or cafe creates no second request | Not Run | Needs a live Master database to exercise the uniqueness path. | — |
| 3 | Subscription payment does not provision the tenant before admin approval | Not Run | Needs the provisioning workflow against PostgreSQL. | — |
| 4 | Approved provisioning creates an isolated tenant database, applies migrations and seed data, records status, and survives retry/failure | Not Run | Tenant provisioning creates a real database and role; no PostgreSQL in this environment. Retry behaviour at the application layer is covered by unit tests only. | — |
| 5 | The owner is notified only after the tenant environment is ready | Not Run | Needs the provisioning workflow and host; the configured notification provider is `Log` and sends nothing. | — |
| 6 | Tenant isolation prevents access to another cafe's data through direct ids, query parameters, or other untrusted context | Not Run | The data-access boundary needs two real tenant databases. Unit tests cover only the request, authorization, and resolution boundaries; see the isolation risk acceptance OI-011 in `architecture/open-items-register.md`. | — |
| 7 | Owner and staff authorization, including branch and station restrictions, is enforced server-side | Not Run | Executed at request level against a running host. Every controller action is covered by the default-deny unit test; that is not a substitute for the hosted check. | `DefaultDenyCoverageTests` |
| 8 | A valid table QR opens the correct cafe, branch, and table; an invalid or inactive QR fails safely | Not Run | Needs a running host and provisioned tenants. | — |
| 9 | The guest browses and searches the menu, configures a basket, and submits an order without an account | Not Run | Needs a running host and PostgreSQL. | — |
| 10 | Server validation rejects stale prices, unavailable products, invalid table context, and invalid tenant context | Not Run | Needs a running host; the rules are unit-tested but not exercised over HTTP here. | — |
| 11 | Repeated submission and retries create only one intended order | Passed | Unit level only: a repeated idempotency key, a concurrent duplicate, and a retry after a partially persisted submission each leave one order. The HTTP path and a real database were not exercised. | `OrderSubmissionReplayTests`: `ARepeatedSubmissionWithTheSameKeyPersistsOneOrder`, `AConcurrentDuplicateInsertLeavesTheWinnersSingleOrder`, `ARetryAfterTheCommittedResponseWasLostReplaysTheStoredOrder` |
| 12 | Staff accept and reject orders and see audit attribution | Not Run | Needs a running host and PostgreSQL. | — |
| 13 | Order More creates a separate additional order for the same table context | Not Run | Needs a running host and PostgreSQL. | — |
| 14 | Captain-assisted orders use the authenticated Captain, keep the customer display-name snapshot, and apply the same validation and billing rules | Not Run | Needs a running host and PostgreSQL. | — |
| 15 | Free and Paid WiFi policies behave correctly, paid WiFi appears in the same bill, and token generation is duplicate-safe | Not Run | Needs a running host and PostgreSQL. Duplicate-safe voucher assignment is unit-tested only. | `VoucherAssignmentReplayTests` |
| 16 | Cash is confirmed by staff; an online payment stays pending until the configured confirmation path succeeds | Not Run | Needs a running host and PostgreSQL; the mock payment provider was not exercised over HTTP. | — |
| 17 | Cash, online, and hybrid settlement reconcile total, paid, and remaining without double-counting a payment | Not Run | Needs a running host and PostgreSQL. Single-effect payment confirmation is unit-tested only. | `PaymentConfirmationReplayTests`: `ARepeatedConfirmationWithTheSameKeyPersistsOnePayment`, `ARetryAfterBillCompletionFailedKeepsOnePayment` |
| 18 | A fully paid bill produces receipt data and a local paper receipt print job | Not Run | Needs a running host and PostgreSQL. Receipt and print-job single-effect behaviour is unit-tested only. | `ReceiptCreationReplayTests`, `PrintJobCreationReplayTests` |
| 19 | The Windows or Android connector prints to the pilot printer profile with observable failure and retry, and no duplicate job | Not Run | Needs connector hardware and a running host; no printer is available in this environment. | — |
| 20 | Inventory CRUD, receiving, consume/waste/adjustment, history, low-stock, and expiry alerts reconcile against a controlled dataset | Not Run | Needs a running host and PostgreSQL. Stock movements are unit-tested for single effect only. | `StockMovementReplayTests` |
| 21 | Attendance QR rejects invalid, expired, and wrong-branch tokens and records the authenticated staff member | Not Run | Needs a running host and PostgreSQL. A repeated or concurrent scan producing one attendance record is unit-tested only. | `AttendanceScanReplayTests` |
| 22 | OCR menu extraction stays a draft until the owner reviews and explicitly applies it | Not Run | Needs a running host and PostgreSQL; the configured menu-import provider is the deterministic `Fake` boundary. | — |
| 23 | Core dashboard metrics reconcile against a defined dataset, with no claim of net profit | Not Run | Needs a running host and a controlled dataset; no reporting dataset is available here. | — |
| 24 | AI insights are structured and grounded in defined inputs, with manual fallback for online-payment evidence | Not Run | Needs a running host. The configured providers are `None`, so only the deterministic fallbacks are reachable. | — |
| 25 | Arabic RTL and English LTR core journeys are usable on the agreed devices and viewports | Not Run | Client rendering is outside this backend repository and no device matrix was supplied. | — |
| 26 | Health checks, structured logs, metrics, and the alerts needed for release operations are configured | Not Run | `/health/live` and `/health/ready` are mapped, but no host was started, so readiness against PostgreSQL is unproven. | `src/CafeHub.WebApi/Program.cs` (health mapping) |
| 27a | The automated unit test suite passes | Passed | Local full suite on this branch after merging `development` (which includes the PR #192 metrics fix): exit code 0, 3942 passed, 0 failed, 11 skipped, 3953 total. This is a local result, not a CI result. | `dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --no-build --configuration Release`, 2026-11-29 |
| 27b | Required CI checks pass | Not Run | CI was not monitored or polled. The last observed run on the pre-correction head `07cba15` failed six metrics tests; PR #192 fixed that defect and is merged, but no run on the corrected head has been inspected. The owner must verify the required checks. | `CI / build-and-test`, run 46278585384 (historical, not evidence for the corrected head) |
| 27c | No unresolved critical or high security or data-isolation defect remains without explicit risk acceptance | Not Run | The security workflow results and the manual isolation check are owner-supplied and are not in this environment; the isolation risk acceptance itself is recorded as OI-011. | — |
| 28 | Backup, restoration, recovery, supported-browser/device, and performance criteria have approved values or an explicit release decision | Not Run | No approved values were supplied; the targets are still open in the TBD register (TBD-17, TBD-19). | — |

## Manual check results

These are the hand-run checks carried over from the CFMD-353 report. None was re-run in this delivery, so all remain **Not Run**; they require a real PostgreSQL instance, a running host, and the owner's judgement.

| Check | Status | Date | Observed result | Ran by |
|---|---|---|---|---|
| Master migrations applied twice | Not Run |  | Not run: no PostgreSQL instance in this environment. |  |
| Admin login, refresh, logout, lockout, and `me` | Not Run |  | Not run: needs a running host. |  |
| Plan creation | Not Run |  | Not run: needs a running host and PostgreSQL. |  |
| Owner registration, payment, approval | Not Run |  | Not run: needs a running host and PostgreSQL. |  |
| Provisioning run twice with no duplicates | Not Run |  | Not run: needs PostgreSQL to create tenant databases. |  |
| Tenant database content (schema, role, seeded Owner, settings row) | Not Run |  | Not run: needs PostgreSQL. |  |
| Status endpoint | Not Run |  | Not run: needs a running host. |  |
| Tenant owner login, refresh, logout, and `me` | Not Run |  | Not run: needs a running host and a provisioned tenant. |  |
| Cafe profile get, update, and stale update | Not Run |  | Not run: needs a running host and a provisioned tenant. |  |
| Branches create, list, update, lifecycle | Not Run |  | Not run: needs a running host and a provisioned tenant. |  |
| Cross-tenant attempts (token of cafe A on cafe B) | Not Run |  | Not run: needs two provisioned tenants. |  |
| Prompt 11 isolation script | Not Run |  | Not run: needs PostgreSQL and a running host. |  |
| Security headers, HTTPS redirect, CORS, and rate limits | Not Run |  | Not run: needs a running host; the transport options are unit-tested only. |  |
| Secret scanning run | Not Run |  | Not run: no secret-scanning run was performed in this environment. |  |
| Dependency audit run | Not Run |  | Not run: no dependency file changed in this documentation sub-task, so no audit was triggered. |  |

## Documentation checks (automated, executed)

| Check | Status | Date | Result | Ran by |
|---|---|---|---|---|
| Endpoint coverage: every controller route template appears in the endpoint table | Passed | 2026-11-29 | 208 controller actions extracted from the controllers, including the three tenant-auth actions whose class route is the `TenantRouteConstants.ApiV1` constant. The table has 210 rows because it also documents the two health endpoints mapped in `Program.cs` (`/health/live`, `/health/ready`). Every controller action is documented. | Agent |
| Configuration coverage: every key in the configuration template appears in the configuration reference | Passed | 2026-11-29 | No key present in `src/CafeHub.WebApi/appsettings.template.json` is absent from `architecture/api-and-configuration-reference.md`. | Agent |
| Relative links and duplicate headings in the four delivery documents | Passed | 2026-11-29 | No broken relative link and no duplicate heading in `architecture/api-and-configuration-reference.md`, `architecture/run-guide.md`, `architecture/verification-report.md`, `architecture/open-items-register.md`. | Agent |

## Unit test results (automated, executed)

| Suite | Status | Date | Result | Ran by |
|---|---|---|---|---|
| `dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --no-build --configuration Release` | Passed | 2026-11-29 | Failed 0, Passed 3942, Skipped 11, Total 3953; exit code 0 | Agent |
| Test inventory against the pre-CFMD-495 baseline | Passed | 2026-11-29 | 3926 baseline test names, all still present; 3950 names listed now; the 24 additions come from CFMD-495 (PR #190) | Agent |

### Continuous integration history

| Run | Head | Result | Interpretation |
|---|---|---|---|
| `CI / build-and-test`, run 46278585384 | `07cba15` (before the metrics test fix) | Failed: six cases of `ApplicationMetricsTests.EachCounterIsALongCounterWithItsDocumentedUnit`; the format and build steps passed | An order-dependent test-initialization defect, not a CFMD-496 change. PR #192 fixed it and is merged into `development`; the historical failure does not show whether the corrected head passes. |
| `CI / build-and-test` on the corrected head | this correction commit | Not Run | CI was not monitored or polled. The owner must inspect the required checks. |

## Build and format results (automated, executed)

| Check | Status | Date | Result | Ran by |
|---|---|---|---|---|
| `dotnet build CafeHub.Backend.sln --no-restore --configuration Release` | Passed | 2026-11-29 | 0 errors, 5 warnings; all five warnings pre-date this delivery (`Printer.cs` CS8604 twice, `WifiPackage.cs` CS8604, `SubmitOrderCommandHandler` CS9113, `OrderDecisionCommandHandlerTests` CS8714) | Agent |
| `dotnet format CafeHub.Backend.sln --verify-no-changes --no-restore` | Passed | 2026-11-29 | Exit code 0, no formatting change required | Agent |
| `git diff --check` | Passed | 2026-11-29 | No whitespace error | Agent |
| Scope check: `git diff --name-only origin/development...HEAD` | Passed | 2026-11-29 | Documentation under `architecture/` only; no source, test, project, or configuration file changed | Agent |

## Notes

- The CFMD-353 report recorded a unit-suite figure from 2026-11-03; that figure is superseded by the 2026-11-29 run above and is not used as evidence for this story.
- Every release gate scenario that needs PostgreSQL, a running host, a device matrix, or physical printer hardware is recorded as **Not Run** with that reason rather than being inferred from unit tests. Where unit tests do prove a narrower application-level guarantee, the row names the test class so the claim can be checked.
- CI was not monitored or polled for any pull request in this story. The historical run on `07cba15` failed on the metrics test defect fixed by PR #192; no run on the corrected head was inspected, so CI stays unverified until the owner checks it.
- The documentation checks are offline: they compare the documents with the code and the configuration template in this repository, and they do not prove that a reader at a browser renders them identically.
