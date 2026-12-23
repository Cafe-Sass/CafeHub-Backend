# Architecture Decisions

Organizational baseline for the CafeHub backend, derived from the CafeHub PRD (CH-PRD-001 v1.0) and the Stage-1 backend story. Companion document: `architecture/database-schema-decisions.md`.

## Structure

- The backend follows Clean Architecture with the solution `CafeHub.Backend.sln` containing `CafeHub.Domain`, `CafeHub.Application`, `CafeHub.Infrastructure`, `CafeHub.WebApi`, and the single test project `CafeHub.UnitTests` (all `net10.0`).
- Backend WebApi is the only deployable for the MVP. Modules are not microservices (PRD section 10.1).

## Layers and reference direction

| Layer | Depends on | Role |
|---|---|---|
| Domain | nothing | Business rules only |
| Application | Domain | Use cases, orchestration, module boundaries |
| Infrastructure | Application, Domain | EF Core, external services, configuration |
| WebApi | Application, Infrastructure | Composition root and HTTP surface only |

- Allowed references are exactly those rows; anything else (for example WebApi referencing Domain, or tests referencing WebApi) is rejected in review.
- CafeHub.WebApi is created in sub-task BE_Scaffold_WebApi_Project (CFMD-206); only the class libraries and the unit test project exist at this stage so Application and Infrastructure can be authored in parallel without depending on a host.
- Shared files `Directory.Build.props`, `Directory.Packages.props`, and `.editorconfig` arrive in a dedicated conventions task (CFMD-212); package versions are inline in project files until then.

## Application-layer Modular Monolith

- Business code lives in Application organized as modules with explicit boundaries. The planned module folders of the one deployable backend are:

  - `Tenancy` (tenant context contracts; Database & Tenant domain is the infrastructural side)
  - `Onboarding` (registration, plan selection, approval flow, provisioning requests)
  - `Subscriptions` (plan catalog, subscription lifecycle, initial payment states)
  - `Identity` (owner and staff authentication and permission boundaries)
  - `CafeConfiguration` (profile/branding, branches, tables, QR generation)
  - `Menu` (catalog, branches availability, OCR draft import review)
  - `Ordering` (guest and Captain-assisted orders, acceptance, Order More)
  - `Billing` (bills, payment records, Hybrid settlement, receipts)
  - `WiFi` (packages, token issuance)
  - `Inventory` (operational stock only; no Sprint 1 tables)
  - `Attendance` (QR check-in/out)
  - `Reporting` (dashboard metrics, insight cards)
  - `Notifications` (provider-agnostic boundary contract only)
  - `Printing` (local print job dispatch boundaries)

- The list is organisational only. No module folder, entity, DTO, or use case is created in this sub-task; folders appear when real work for a module begins.

## CQRS and validation

- The backend uses CQRS with MediatR pinned to exactly 12.5.0 (last Apache-2.0 release; 13 or later is forbidden) plus FluentValidation, both installed through `Directory.Packages.props` (versions and approval rules live in the dependency policy). Command and query contracts with their handler contracts live in `CafeHub.Application.Abstractions.Messaging`, and every request returns `Result` or `Result<T>`.
- Maps (AutoMapper/Mapster) and generic repository wrappers stay out of scope here per Stage 1 constraints.

## Error codes

Every use case returns a typed `Result` from the namespace `CafeHub.Application.Abstractions.Results` instead of using exceptions for expected failures. A success carries no error; a failure carries exactly one `Error` with a stable machine-readable `Code`, a human-readable `Message`, and an `ErrorType` (`Failure`, `Validation`, `NotFound`, `Conflict`, `Unauthorized`, `Forbidden`).

- Error codes follow the convention `<Module>.<Reason>`, for example `Tenant.NotFound`.
- A module declares its errors in exactly one static class named `<Module>Errors` inside the module folder. That class exposes ready-made `Error` factories or values so every call site reuses the same codes.
- Error messages are safe for clients: they never contain secrets, connection strings, stack traces, or raw exception text.
- Validation failures use `ValidationError` with the code `Validation.Failed`; it carries one `FieldError` (field name plus message) per invalid field.

## Error responses to clients

Every failed `Result` reaches clients in one RFC 9457 ProblemDetails shape. The mapper `ErrorProblemDetailsMapper` in `src/CafeHub.WebApi/Errors` is the single mapping place (CFMD-246); controllers use the helper `Result.ToProblemResult(HttpContext)` and never build error JSON by hand.

| ErrorType | Status | Title | `type` link |
|---|---|---|---|
| Validation | 400 | Bad Request | `https://tools.ietf.org/html/rfc9110#section-15.5.1` |
| Unauthorized | 401 | Unauthorized | `https://tools.ietf.org/html/rfc9110#section-15.5.2` |
| Forbidden | 403 | Forbidden | `https://tools.ietf.org/html/rfc9110#section-15.5.4` |
| NotFound | 404 | Not Found | `https://tools.ietf.org/html/rfc9110#section-15.5.5` |
| Conflict | 409 | Conflict | `https://tools.ietf.org/html/rfc9110#section-15.5.10` |
| Failure | 500 | Internal Server Error | `https://tools.ietf.org/html/rfc9110#section-15.6.1` |

- The table is mirrored in the mapper's XML summary; the two must stay identical.
- Every ProblemDetails carries the machine-readable `code` extension (the `Error.Code`) and a `traceId` extension (`Activity.Current?.Id ?? HttpContext.TraceIdentifier`); a correlation identifier is a later story.
- Validation responses use `ValidationProblemDetails`: the `Errors` dictionary lists every field-level message in validator order. A validation `Error` without field errors maps to the same 400 as a standard ProblemDetails.
- Titles and `type` links mirror the RFC 9110 defaults of ASP.NET Core (`ProblemDetailsDefaults`), so standard ASP.NET Core client-error links stay consistent.
- ProblemDetails extension members (`code`, `traceId`) are serialized as top-level JSON members, exactly as RFC 9457 requires ("extension members appear in the same namespace as other members").

## Exception responses (proposed, pending owner confirmation)

Unhandled exceptions leave `GlobalExceptionHandler` (`src/CafeHub.WebApi/Errors`) in `GlobalExceptionHandler`, registered with `AddExceptionHandler` and `app.UseExceptionHandler()` in `Program.cs` together with `AddProblemDetails()`. The handler reuses `ErrorProblemDetailsMapper` for every response.

| Thrown exception | Status | `code` | Response body |
|---|---|---|---|
| Any unhandled exception | 500 | `Server.Unexpected` | Fixed generic detail, no exception message, no stack trace, no internals |
| `TenantContextMissingException` | 400 | `Tenant.ContextInvalid` | Fixed generic detail |
| `InvalidTenantContextException` | 400 | `Tenant.ContextInvalid` | Same body as missing context |
| `TenantInactiveException` | 404 | `Tenant.Unavailable` | Fixed generic detail |
| `TenantConnectionNotConfiguredException` | 404 | `Tenant.Unavailable` | Same body as inactive tenant |

- The two 404 rows use one identical body so a caller cannot tell whether a tenant exists, is inactive, or has an unconfigured connection (fail closed).
- A tenant bearer token presented on a `/t/{slug}` route whose resolved tenant differs from the token's `tid` claim is treated as an unavailable tenant: 404 `Tenant.Unavailable` with the same body. Authentication events log only the failure category (`token_kind`, `tenant_mismatch`, or `no_tenant_context`), never the token or the tenant identifier.
- Responses never contain tenant identifiers, setting names or values, or connection strings. The server log records the exception object, the exception type name, and the safe trace identifier, at Error level, exactly once per request, and never request bodies, the requested slug, bearer tokens, connection strings, passwords, or other secret values.
- Every log written while a resolved tenant context is active carries a `TenantId` logging scope. Logs written before tenant resolution carry no such scope, and tenant-resolution rejections log only a failure category (`malformed_slug` or `unavailable`), never the requested slug.
- Any other `TenantIsolationException` subtype added later falls back to the `Tenant.ContextInvalid` 400 row (fail closed) until it is mapped explicitly.

## Testing

- The repository has exactly one test project, `tests/CafeHub.UnitTests`, using xUnit v2 with hand-written fakes. No Integration tests, no Architecture tests, no Testcontainers, no in-memory/SQLite database providers, no mocking library, and nothing that requires a running database or network at Stage 1.
- Accepted risk: real database-level isolation cannot be proven by unit tests. The PRD requires automated cross-tenant isolation tests with at least two isolated tenants covering request, authorization, and data-access boundaries (FR-PLT-002). At foundation stage those boundaries are covered only at logic level: fail-closed connection resolution, missing/invalid/inactive context handling, and no cross-tenant fallback are unit-tested with fakes, while true database-level proof waits for the dedicated isolation test work. This gap is deliberate and recorded, not silently dropped.

## Database-level tenant isolation verification (Pending owner confirmation)

- Decision: database-level tenant isolation is verified **manually** — by running the check script and its before-release checklist recorded in `database/postgresql-commands.md` against the deployed database layout — and the assertion is that these manual checks, not automated tests, prove cross-tenant denial at the database boundary until the dedicated isolation test work arrives. The limitation is recorded here deliberately, not silently accepted.
- Why the limitation exists: the repository's Stage-1 testing policy (the `Testing` section above) allows exactly one unit-test project with hand-written fakes and forbids integration tests, Testcontainers, and anything requiring a running database — so the FR-PLT-002-style proof ("Automated tests using at least two isolated test tenants prove cross-tenant access is denied at the relevant request, authorization, and data-access boundaries") cannot execute in this stage; the database-level fail-closed logic (connection resolution, context validation) is covered by unit tests with fakes, but a real PostgreSQL privilege model cannot be exercised without a real server.
- PRD anchors (IDs and section titles verified against the local PRD before citation): FR-PLT-002 — Tenant data isolation (MUST); PRD section 10.2 "Tenant Data Architecture" (its bullet "Test isolation between multiple tenant databases."); PRD section 14 "MVP Acceptance and Release Gate" — its exception rule "Any exception requires a documented owner and explicit risk acceptance." and its gate item "Automated tests and CI pass; no unresolved critical/high security or data-isolation defect remains without explicit risk acceptance."; PRD section 11.9 "Maintainability and Testability" ("Critical business calculations and state transitions require automated tests.").
- Compensating controls: the manual isolation script and before-each-release checklist (`database/postgresql-commands.md`, checks C1–C5 plus positive controls and the disposable-environment teardown audit); per-tenant least-privilege roles and restricted Master roles created exactly as that document prescribes; code-level fail-closed unit tests (missing/invalid/inactive context handling and never-falling-back-to-Master resolution, `tests/CafeHub.UnitTests`); and the manual checklist run included in release sign-off, where any deviation requires the documented owner and explicit risk acceptance of PRD section 14.
- This entry does **not** claim the risk is accepted: under PRD section 14's exception rule the acceptance decision — after reviewing the compensating controls — belongs to the owner, who records it below.
- Owner: ______________________  Date: ______________

## MVP tenant identifier source: the URL path prefix /t/{slug} (Proposed, pending owner confirmation)

- Decision: the MVP tenant identifier source is the URL path prefix `/t/{slug}` — tenant-scoped
  routes carry the tenant prefix `/t/{slug}` before the version segment, e.g.
  `/t/{slug}/api/v1/{resource}`; platform routes carry no tenant prefix. The owner decision
  dates from 2026-10-19; this recording of it is proposed and waits for the owner's confirmation
  in the PR conversation (Feature/250_SA_ApiVersioningAndRouteConventions). The route template,
  examples, reserved-prefix rule, version rules, and rejected alternatives are documented in
  `architecture/route-conventions.md`.
- Customer QR resolution (Task 45, proposed pending owner confirmation). The URL slug selects
  the active cafe through the Master registry. The selected Tenant database resolves the current
  table code and checks the branch and table lifecycle states. The management API returns JSON
  link data for the public app to render and print. The guest resolver uses the existing Global
  per-client-IP limit. A platform-wide QR index would duplicate tenant data and create a second
  source for rotation and lifecycle decisions.
- Why the path prefix: keeping the tenant identifier in the URL makes tenant scope visible and
  shareable, works without wildcard TLS or custom domains, and matches the fail-closed rules in
  `architecture/database-schema-decisions.md` (the slug stays an untrusted value until validated;
  PRD section 10.2: a caller-supplied tenant identifier alone is never proof of authorization).
- Not residents of this decision: header-based and subdomain tenant identification — both are
  described only as "not chosen for the MVP by owner decision of 2026-10-19" in
  `architecture/route-conventions.md`; the owner made that call, this document merely records it.
- PRD anchors (verified by grep against the local PRD on 2026-10-23): PRD section 10.4 "API
  Behavior" (the API contract must define tenant and branch resolution behavior and a versioning
  strategy before production sign-off, and the PRD does not lock the final endpoint route naming).

## Ownership

| Item | Owner role | Named assignee |
|---|---|---|
| `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, build workflows | Build & DevEx owner | TBD |
| `architecture/*.md` decision records | Architecture owner | TBD |

## Local configuration

The WebApi reads real credentials locally through User Secrets or environment variables; no credential is committed to Git.

- Required setting keys (names equal the constants in `CafeHub.Infrastructure.ConfigurationKeys`):
  - `ConnectionStrings:Master`
  - `ConnectionStrings:TenantDesignTime`
  - `TenantConnections:<SecretReference>` — one connection string per tenant secret reference
- Set locally with User Secrets (placeholders in `<>`; replace with real local values, never committing them):

  ```text
  dotnet user-secrets set "ConnectionStrings:Master" "<master-connection-string>" --project src/CafeHub.WebApi
  dotnet user-secrets set "ConnectionStrings:TenantDesignTime" "<tenant-design-time-connection-string>" --project src/CafeHub.WebApi
  dotnet user-secrets set "TenantConnections:<SecretReference>" "<tenant-connection-string>" --project src/CafeHub.WebApi
  ```

- Equivalent environment variable names (`__` is the multi-level separator):
  - `ConnectionStrings__Master`
  - `ConnectionStrings__TenantDesignTime`
  - `TenantConnections__<SecretReference>`
- `src/CafeHub.WebApi/appsettings.template.json` lists every key the implementation expects with placeholders; the file name is not loaded by ASP.NET Core automatically. Design-time migrations additionally require the `ConnectionStrings__TenantDesignTime` environment variable (see TenantDbContextFactory). The full onboarding README arrives with CFMD-218.

## Registration data and the password hash retained in the Master (Confirmed, owner decision, 2026-10-21)

- Decision: the onboarding request in the Master database captures the registration data a new Tenant database needs — the owner's full name, email, phone number when present, cafe name, and the owner's password hash — and provisioning copies it when seeding the new Tenant database (`architecture/erd-master.md` documents the per-field mapping). The Master keeps its own copy, including the password hash, permanently for now, on every request: `Approved`, `Rejected`, and `Cancelled` alike.
- Risk: the Master thereby holds password hashes for all registrants — approved or rejected — which makes it a high-value target, and a Master copy goes stale the moment an owner changes the password in the Tenant Application; it must never be treated as an authentication source.
- Compensating controls: the sensitive-column rules recorded in `architecture/erd-master.md` (hasher-produced value only; written once at registration; read only by the provisioning seed; never returned by views or review queries; never serialized into audit snapshots; never used for Master authentication); least-privilege access to the Master database with provisioning as the only workflow that reads the column; backup and encryption specifics for the Master database remain open under PRD TBD-19 and are not decided by this document.
- Revisit option: a later decision may clear the hash column after provisioning succeeded, keeping the record itself — clearing a column is not a record deletion and stays consistent with the logical-deletion policy (PRD section 9, rule 23). Clearing is not scheduled now; it is recorded as an explicit option so the retention is a reversible choice rather than a permanent necessity.
- Rejected alternative: keeping no registration data on the Master (provisioning would consume transiently-passed values with no durable, auditable source, losing the traceability and retry safety the seed needs); retaining it in plaintext (never — the database only ever sees a hasher-produced value, PRD section 11.1).

## Task 47 — Menu Products (CFMD-397)

- **Station cardinality — Approved by Owner.** A product may have zero or one active station
  assignment per branch. Products without an active assignment are routed to the branch's
  manual/unassigned queue.
- **Unassigned products — Approved by Owner.** Products without a station assignment appear in a
  manual/unassigned queue accessible to authorized staff within the relevant branch.
- **Station reactivation — Approved by Owner.** Preserve existing product-station assignments when
  a station or branch becomes inactive. Routing resumes automatically when both are active again,
  provided the assignment remains valid.
- **Inactive Assigned Station — Approved by Owner**
  - When an assigned station becomes inactive while its branch remains active, the product becomes
    temporarily unavailable for new guest orders.
  - Do not automatically move the product to the manual/unassigned queue.
  - Preserve the existing station assignment.
  - When the station is reactivated, routing resumes automatically if the assignment remains valid
    and the product and branch are active.
  - Do not expose the product as orderable to guests while its assigned station is inactive.
  - Existing orders retain their original station snapshot and must not be automatically rerouted.
  - Handling existing affected orders remains OPEN for Task 50 design.
- **Hidden category management — Approved by Owner.** Users with `cafe.menu.manage` can access products
  in effectively hidden categories only through an explicit administrative filter. Ordinary menu
  reads enforce effective category visibility, which requires an active category and, for a child
  category, an active parent.
- **Station API — Approved by Owner.** Manage product-station assignments exclusively through a
  separate branch-scoped API resource.
- **Product images — Approved by Owner.** Product images are deferred from the Task 47 remediation
  and remain an outstanding PRD `FR-MENU-002` requirement.

**OPEN** — Client compatibility, legacy data migration, backfill, deployment cutover, API request
and response details, concurrency semantics, and all other undecided matters.

### Compatibility and cutover — Approved by Owner

- **Coordinated cutover.** Use a coordinated release only after verifying that all deployed
  clients and integrations can upgrade together. If any consumer cannot move during that release,
  stop and report the specific dependency to the owner. A compatibility window requires a separate
  owner decision.
- **Legacy station writes.** End support for product-level `stationId` writes at cutover.
  Dual writing between the legacy scalar and branch-specific assignments is prohibited.
- **Migration sequence.** Expand → Backfill → Reconcile → Cutover → Contract.
- **Tenant readiness.** Enable new routing for a Tenant only after its backfill, reconciliation
  and integrity checks have passed. Before readiness is established, treat a missing assignment row
  as unresolved for migration purposes.
- **Legacy column and history.** Keep `products.station_id` through reconciliation and approved
  cutover. Remove it only during Contract. Preserve historical data and audit records.
- **Tag writes.** The new write contract uses stable tag IDs. After cutover, legacy text-only writes
  cannot overwrite or rebuild identity-based tag state.

**OPEN** — Complete inventory of deployed frontend/admin clients, SDKs, integrations and backend
instances. Actual production request and response usage and deployed OpenAPI consumers.
PostgreSQL preflight results for each applicable Tenant. Backfill mapping, exception handling and
execution details. Deployment timing and final cutover approval.

### Remediation wire contract — Approved by Owner

Use the Revision 2 wire proposal for the separate branch assignment API and stable-ID tag writes.
Concurrency for station assignment writes uses a branch-local token. Routing has exactly four
states: Assigned, Unassigned, StationInactive and BranchInactive. Product availability and
tenant routing readiness are evaluated independently.

Manual Queue permissions and handling of existing affected orders remain **OPEN** for Task 50.

## Open decisions

- Result/Error model placement — the model lives in Application (CFMD-241); Domain cannot reference it until a later decision.
- Tenant identifier source — the URL path prefix `/t/{slug}` was chosen by the owner on 2026-10-19. Task 45 records the proposed customer QR resolution flow above.
- API versioning style — required before first business endpoint (PRD section 10.4); the path-segment `v1` proposal is documented in `architecture/route-conventions.md` and stays open until the owner confirms it.
- Notification provider/channels — PRD TBD-09.
- Payment provider(s) — PRD TBD-02.
- First access for Support-created onboarding requests — such requests carry no owner password hash by design; how the owner first signs in to that tenant (for example an invite/set-password flow) is undecided and was deliberately not designed in CFMD-258.

None of these may be invented during scaffolding; each is decided by its PRD owner with a recorded decision.
