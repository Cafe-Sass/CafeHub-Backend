# Open items register

Story CFMD-494 (BE - Release Hardening), Epic CFMD-361. Started as the Story CFMD-353 (BE - Delivery and Handover) register; the items raised by that story are retained unchanged.

Collected from the `Assumptions and open items` sections of every merged PR in this epic (verified via `gh pr list --state merged` and `gh pr view <number>`), plus items carried over from the story prompt, the architecture/ERD documents, and the product requirements TBD register. Each item has an id, the PR that raised it, and a proposed next step labelled "Proposed, pending owner confirmation".

Items are grouped by area: decisions pending, the TBD register, risks / accepted risks, and follow-ups. Manual-verification refactor PRs #83 and #84 are called out explicitly.

## TBD register status

Every TBD of the product requirements, with its current status and the Proposed default that the code actually carries today. A default in code is not a decision: the item stays open until the owner records the decision. `No default` means the feature is not built yet, so nothing in code settles the question.

| Id | Open decision | Status | Proposed default currently in code |
|---|---|---|---|
| TBD-01 | Subscription plan catalog: names, entitlements, limits, prices, billing periods | Open | No default catalog. Plans are data created through the platform admin endpoints; the code enforces the model, not the commercial values. |
| TBD-02 | Production payment provider for subscription and cafe bill payments | Open | `Payments:Provider` accepts only `Mock`; `Payments:Mock:Outcome` defaults to `Succeed`, and startup refuses the mock provider outside Development unless `Payments:Mock:AllowOutsideDevelopment=true`. |
| TBD-03 | Refund policy after an admin rejects a paid onboarding request | Open | No default. No subscription refund path exists in code. |
| TBD-04 | Subscription expiry, grace, suspension, reactivation, cancellation, and renewal rules; proration | Open, defaults in code | `Subscription:GraceDays=3`, `Subscription:SuspendedRetentionDays=90`, `Subscription:RenewalRequestLifetimeDays=7`. Plan upgrades take effect at the next renewal; no proration is computed. |
| TBD-05 | Authoritative online-payment confirmation and any AI evidence fallback | Open | No default. An online payment remains `Pending` until a confirmation path succeeds, and only the mock provider is available (TBD-02). |
| TBD-06 | Refund and chargeback handling for cafe customer payments | Open, partial implementation | Refund requests are recorded with a status transition set and per-event audit; the financial policy that decides them is not encoded. |
| TBD-07 | Paid WiFi redemption method, token release timing, expiry, reissue, and refunds | Open, partial implementation | Vouchers move through `Available`, `Assigned`, and `Void`; package validity, expiry, reissue, and refund rules have no code default. |
| TBD-08 | WiFi router or platform integration | Open | No default. Vouchers are issued as codes for staff to hand over; no router integration exists. |
| TBD-09 | Notification provider, channels, retries, and fallbacks | Open, defaults in code | `Notifications:Provider=Log` records attempts and sends nothing; `Notifications:Retry:MaxAttempts=3` with delays `[60, 300, 1800]` seconds; the retry worker is off unless `Notifications:Worker:Enabled=true`. |
| TBD-10 | Minimum customer display information and guest data retention/deletion | Open | The guest receipt returns lines and payments with no staff identity; no guest retention or deletion job exists. |
| TBD-11 | Who operates the attendance QR (manager account, designated person, or in-cafe device) | Open | QR sessions are issued and revoked by a staff account holding `attendance.qr.manage`; the operational model is not fixed. |
| TBD-12 | Staff role and permission matrix, including cashier and branch access | Open, catalog in code | The permission catalog is enforced server-side and owner-only codes are excluded from staff grants; the approved matrix that decides who receives each code is still open. |
| TBD-13 | Pilot printer models, connection methods, and supported Windows/Android versions | Open, profiles in code | Printer profiles are limited to ESC/POS 80 mm (48 columns) and ESC/POS 58 mm (32 columns), both CP437; no hardware matrix is claimed. |
| TBD-14 | Egyptian Tax Authority eReceipt/eInvoice integration | Open | No default. No tax-authority integration exists; receipts are CafeHub data and paper print jobs. |
| TBD-15 | Promotion and discount rules, eligibility, stacking, usage limits | Open, partial implementation | Promotional banners with an ordered display and an active limit exist; no discount or stacking engine exists. |
| TBD-16 | Final revenue definition, refund/cancellation treatment, AOV denominator, WiFi attach-rate eligibility | Open | Operational counters only (orders, payments, print jobs); no business revenue, AOV, or attach-rate figure is computed, so no definition is implied. |
| TBD-17 | Performance targets, capacity assumptions, supported browsers/devices, load-test thresholds | Open | No default. No load test or threshold is defined. |
| TBD-18 | Availability measurement and whether 99.5% becomes an external commitment | Open | No default. Health endpoints exist for probing; no availability measurement or SLO is configured. |
| TBD-19 | Backup retention, frequency, RPO, RTO, restoration-test cadence | Open | No default. No backup or restoration procedure is configured by the code. |
| TBD-20 | Data retention and tamper-resistance for audit logs | Open, partial implementation | Tenant audit entries are written per sensitive action; no retention window, immutability, or tamper-resistance mechanism exists. |
| TBD-21 | Customer review URL behaviour and the fallback when a branch has no review URL | Open | No default. A review URL is not modelled in code. |
| TBD-22 | AI provider/model, approved data context, confidence thresholds, cost controls, failure behaviour | Open, defaults in code | `Ai:Insights:Provider=None`, `Ai:Discovery:Provider=None`, `Ai:MenuImport:Provider=None`; menu import also accepts `Fake` or `MenuExtractionApi`. The latter reads JPG, PNG and WebP only (a PDF marks the session `Failed`), and the service's confidence and review metadata are not stored. Any other value stops startup. |

## Decisions pending (owner confirmation)

| Id | Item | Raised by | Proposed next step |
|---|---|---|---|
| OI-001 | Branch name uniqueness: the Tenant ERD defines no unique constraint on `branches.name` and the PRD does not require one, so no unique index or migration was added; duplicate branch names are allowed. | PR #96 (CFMD-349), also PR #99 and PR #102 | Proposed, pending owner confirmation: owner decides whether to add a case-insensitive unique index on `branches.name`; doing so requires an ERD amendment and a Tenant migration. Rejected alternative: silently add a unique index now. |
| OI-002 | `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 is installed in `Directory.Packages.props` but was missing from `architecture/dependency-policy.md`; added as Proposed because the OpenAPI prompt did not approve a viewer. The Agent never approves a package. | PR #101 (CFMD-357) | Proposed, pending owner confirmation: owner approves or removes the package and updates `Directory.Packages.props` accordingly. |
| OI-003 | `Microsoft.AspNetCore.Authentication.JwtBearer` is marked "(proposed, pending owner confirmation...)" in the existing dependency-policy table. | PR #101 (CFMD-357) / existing policy | Proposed, pending owner confirmation: owner approves the package. |
| OI-004 | Warnings-as-errors not enabled in this story. | PR #100 (CFMD-356) | Proposed, pending owner confirmation: enable `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` as a follow-up once all warnings are cleaned. |
| OI-005 | Production-code warning `OwnerPasswordHasher.cs(12,40)` CS8625 (cannot convert null literal to non-nullable reference type) is out of scope for test-project warning cleanup. | PR #100 (CFMD-356) | Proposed, pending owner confirmation: fix in a follow-up story. |
| OI-006 | `BranchLifecycleStatus` modeled as `BranchLifecycleStatus?` on `ListBranchesQuery.Status`; unknown enum values map to a `status` field error that never echoes the value. If the owner prefers `status` as a raw string parsed in the handler, that is a separate decision. | PR #97 (CFMD-350) | Proposed, pending owner confirmation: owner confirms the `Status` model choice. |
| OI-007 | Lifecycle action route names `POST /branches/{id}/suspend`, `/reactivate`, `/retire` are Proposed; rejected alternative: a `PATCH` with a status body. | PR #99 (CFMD-352) | Proposed, pending owner confirmation: owner confirms route names. |
| OI-008 | The repository did not contain a `database/postgresql-commands.md` file, so the run guide pointed at `architecture/database-conventions.md` and `architecture/database-schema-decisions.md` instead. | PR #102 (CFMD-354) | **Closed 2026-11-29 (CFMD-496):** `database/postgresql-commands.md` now exists and the run guide points to it for the operator commands and the manual isolation script. |
| OI-009 | CORS origins (`Cors:AllowedOrigins`) and provisioning secrets that each environment must set are open configuration decisions. | PR #102 (CFMD-354) | Proposed, pending owner confirmation: owner sets CORS origins and provisioning secrets per environment. |
| OI-010 | Migrations for already-provisioned tenant databases had no mechanism. | PR #102 (CFMD-354) / story carry-over | **Mechanism delivered; rollout decision still open.** A schema upgrade is queued per tenant with `POST api/v1/admin/tenants/{tenantId}/schema-upgrades` and applied by the tenant schema upgrade worker, which runs only when `Upgrades:Worker:Enabled=true`. Proposed, pending owner confirmation: owner decides when upgrades are queued in production and who approves them, and whether the worker runs in the API host or a separate one. |

## TBDs without a product-requirements id

The numbered TBDs of the product requirements are tracked in the TBD register above. One open question raised by an earlier story has no such id and is kept here.

| Id | Item | Raised by | Proposed next step |
|---|---|---|---|
| OI-012 | Branch name uniqueness is listed as "Proposed decision for the owner" in the story (the ERD and PRD leave it unresolved). | Story CFMD-348 / PR #96 | Same as OI-001; owner decides. No separate TBD number exists in the PRD for this item. |

## Risks / accepted risks

| Id | Item | Raised by | Proposed next step |
|---|---|---|---|
| OI-011 | Two-tenant isolation risk acceptance. Unit tests cover the request, authorization, and tenant-resolution boundaries, and CFMD-495 added single-effect replay tests for the critical flows; the data-access boundary is still verified only by manual check, because the project has no integration or database-backed tests. The release gate therefore records the cross-tenant scenario as Not Run, not Passed. | Story CFMD-348 carry-over / PR #99, restated in CFMD-496 | **Still open at the same scope.** Current status: the automated evidence is unchanged in kind; unit tests cannot open two tenant databases, and the manual isolation script has not been run in this environment. Proposed, pending owner confirmation: the owner either accepts manual-check coverage for the data-access boundary as a release risk, or requires database-backed isolation tests before release. Rejected alternatives: claiming the gate scenario passes on unit-test evidence, and dropping the acceptance without replacement evidence. |

## Manual-verification refactor pull requests (called out explicitly)

The two manual-verification refactor pull requests fixed defects found by hand:

| PR | Title | Defects fixed |
|---|---|---|
| #83 `Rafactor` | fix(onboarding): persist provisioning and payment state | Provisioning and payment state persistence defects found by hand |
| #84 `Refactor` | fix: resolve tenant login permissions and provisioning issues | Tenant credential scoping, tenant role schema access, plan version ids in responses defects found by hand |

## PRD requirement ID mapping

Requirement IDs verified by grep in `Docs/Prd.md` (referenced by ID only; PRD text not quoted):

| Requirement ID | Story / sub-task that delivered it | Status | Reason |
|---|---|---|---|
| FR-CAF-002 | CFMD-348 (sub-tasks CFMD-349, CFMD-350, CFMD-351, CFMD-352) | Delivered | Branch create, list, get, update, lifecycle (suspend/reactivate/retire), concurrency, audit, no physical delete, no hard-coded quota |
| FR-CAF-001 | CFMD-345 / CFMD-346 / CFMD-347 (Prompt 35, cafe profile) | Delivered | Cafe profile create/update/query — prior epic story, not part of CFMD-348 |
| FR-IAM-005 | CFMD-331 (tenant audit writer) | Delivered | Tenant audit actor identity; branch audit entries (`branches.created.succeeded`, `branches.updated.succeeded`, `branches.suspended.succeeded`, `branches.reactivated.succeeded`, `branches.retired.succeeded`) added in CFMD-348 |
| FR-AUD-001 | CFMD-348 (branch lifecycle + create/update audit) | Partially delivered | Sensitive action audit implemented for branches only; other modules deferred to later stories per the ERD |
| FR-CAF-003 | Not addressed in CFMD-348 | Not delivered | Table management belongs to a later story |
