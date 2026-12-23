# Development seed guide

The development seed fills an environment with two realistic demo cafes and enough history to exercise every screen. It is opt-in, never deletes data, and runs in `Production` only through an explicit configuration opt-in.

## What the run creates

| Area | Seed |
|---|---|
| Platform | Two plans (`demo-basic`, `demo-pro`), onboarding requests in `AwaitingPayment`, `PaidAwaitingReview`/`Approved`, and `Rejected` states, and the two approved demo cafes through the normal approval and provisioning flow. |
| Cafes | `demo-nagma` (قهوة نجمة) and `demo-qamar` (قهوة قمر), each with an owner, two branches, five staff accounts, five custom roles, `Bar`/`Kitchen` stations, and 12 tables per branch with QR codes. |
| Menu | Two category levels, 25 products per cafe with sizes, add-ons, tags, caffeine flags, stations, and preparation times, two products unavailable in one branch, active/scheduled/expired banners, and one extracted menu-import session. |
| Inventory | Six items per cafe, two batches per item (some near expiry, some below the low-stock threshold), consumption and waste movements, and the resulting alerts. |
| Payments | Cash, confirmed InstaPay proof, and mixed bills, open bills, a pending proof, and a rejected proof. |
| History | 15 orders per cafe per day for the last 14 days: accepted guest orders, captain orders, rejected orders, expired orders, and WiFi-only orders on Qamar. Closed bills produce receipts. |
| Service | Refund requests in `Open`, `InReview`, `Approved`, and `Rejected`, a guest mute, print jobs in `Succeeded`/`Failed`/`Queued`, and attendance records for the QR and device cafes. |

The run is idempotent and resumable. The second run reports `Exists` for the completed steps, creates no new rows and duplicates no history, and a run that failed half way can always be repeated: it continues from the state the previous run left behind. The next section describes the behaviour.

## Idempotency and resume

Every step finds its demo data by a fixed natural key (the plan key, the owner email, the cafe slug, the branch, role, station, printer, item, product, banner title, or table number) before it creates anything, and reports one of three outcomes: `Created`, `Exists`, or `Skipped` with a short reason. No step treats "the table is not empty" as "the data is complete", and no step deletes or overwrites data to recover from an earlier partial run.

Each platform use case (list plans, register owner, pay, approve, reject) runs in its own dependency-injection scope, exactly like a separate HTTP request, so it starts with a fresh `MasterDbContext`. The per-cafe tenant steps open one scope per cafe because that scope also carries the tenant context and the signed-in owner. The seed clock is a single object shared by all of those scopes, so the simulated dates and times stay consistent for the whole run.

### Resuming the onboarding requests

The platform onboarding step reads the current state of each demo request and runs only the stages that are still missing:

| State found | What the step does |
|---|---|
| Not found | Registers the request, then pays it, then approves or rejects it. |
| `AwaitingPayment` | Pays the existing request, then approves or rejects it. |
| `PaidAwaitingReview` | Approves the two demo cafes or rejects the rejected example. It does not charge again. |
| `Approved` | Does nothing; the request is complete and reported as `Exists`. |
| `Rejected` | Does nothing for the rejected example and reported as `Exists`. |
| `PaymentFailed` / `Cancelled`, or an approved rejected example | The demo cafes stop the run with `Seed.RequestStateConflict`; the two display examples are reported as `Skipped` with the state in the reason. |

Approval creates the tenant, the subscription link and the provisioning job in one transaction, so an approved request always has a queued provisioning job. The cafe steps wait for that job through `Seed:ProvisioningTimeoutSeconds`; a tenant that provisioning left in a failed state is not re-queued by the seed and stops the run with the provisioning timeout message.

## Prerequisites

- .NET 10 SDK and PostgreSQL, as in `architecture/run-guide.md`.
- Master and tenant databases reachable from the API.
- `Provisioning:Worker:Enabled=true`: the seed approves the two requests and waits for the provisioning worker to create the tenant databases.
- `Ai:MenuImport:Provider=Fake`: the fake extraction provider returns deterministic draft rows.
- `Public:AppBaseUrl` set to the origin the frontend uses; the seed builds absolute table and WiFi QR links from it.

## Run locally

Set the opt-in configuration and a demo password through User Secrets. The password must satisfy the normal password policy (12–128 characters with upper, lower, digit, and symbol).

```bash
dotnet user-secrets set "Seed:Enabled" "true" --project src/CafeHub.WebApi
dotnet user-secrets set "Seed:DemoPassword" "<demo-password>" --project src/CafeHub.WebApi
dotnet user-secrets set "Provisioning:Worker:Enabled" "true" --project src/CafeHub.WebApi
dotnet user-secrets set "Ai:MenuImport:Provider" "Fake" --project src/CafeHub.WebApi
dotnet user-secrets set "Public:AppBaseUrl" "http://localhost:5088" --project src/CafeHub.WebApi
```

Apply the Master schema, start the API, sign in as the Super Admin, and run the seed:

```bash
dotnet ef database update --context MasterDbContext --project src/CafeHub.Infrastructure --startup-project src/CafeHub.WebApi
dotnet run --project src/CafeHub.WebApi
```

```http
POST /api/v1/admin/dev/seed
Authorization: Bearer <super-admin-token>
```

The response is `SeedRunResponse`:

- `summary.cafes[]`: slugs, accounts by role, branch and table QR paths and absolute URLs, WiFi QR link, WiFi voucher examples, and one guest order and bill reference per cafe.
- `demoPassword`: the configured `Seed:DemoPassword`, only in this response.
- `secrets[]`: the print-connector and attendance-device keys created by this run. They are shown once; a later run reports the existing items and does not repeat the keys.

`GET /api/v1/admin/dev/seed/summary` returns the stored summary only. Both endpoints return 404 while `Seed:Enabled` is false.

The run waits up to `Seed:ProvisioningTimeoutSeconds` (default 60) per cafe. If provisioning does not finish, the step stops with a message naming `Provisioning:Worker:Enabled`.

## Running in a Production-named pre-launch environment

Our current MonsterASP shared/demo environment runs with `ASPNETCORE_ENVIRONMENT=Production`. That name is kept because it is how the deployed application is configured; it is not the final live business environment. The seed still has to be refused by default in `Production`, so the refusal has an explicit opt-in:

```text
Seed:AllowInProduction
```

Environment variable:

```text
Seed__AllowInProduction
```

Default: `false`.

The seed runs only when every condition holds:

1. `Seed:Enabled=true`.
2. The environment is not `Production`, **or** `Seed:AllowInProduction=true`.
3. The `Host` in `ConnectionStrings:Master` is listed in `Seed:AllowedDatabaseHosts`.
4. The caller is a Super Admin and the request reaches the endpoint.

`Seed:AllowInProduction` is deliberately not implied by `Seed:Enabled`, and it does not change any other environment behaviour. Keep it `false` in Development, Staging, and the future real Production.

To enable it for the MonsterASP demo environment, set these values in the hosting configuration (values are examples only):

```text
Seed__Enabled=true
Seed__AllowInProduction=true
Seed__DemoPassword=<secure-demo-password>
Seed__Profile=Small
Seed__AllowedDatabaseHosts__0=<master-db-host>
```

`Seed__AllowedDatabaseHosts__0` must be the real host from the Master connection string; the default list only contains local hosts. The full MonsterASP checklist is in `docs/monster-deployment-configuration.md`.

After the run completes, keep the generated demo data and turn the endpoints off again:

```text
Seed__Enabled=false
Seed__AllowInProduction=false
```

Disabling `Seed:Enabled` makes `POST /api/v1/admin/dev/seed` and `GET /api/v1/admin/dev/seed/summary` return 404 again. The seeded rows already written stay in the database; disabling the seed never deletes them. `Seed:DemoPassword` may stay configured because it is only read by the seed, but it can be removed from the host once the demo accounts no longer need password resets through the seed flow.

## Run in compose

This repository does not ship a `Dockerfile` or `docker-compose.yml` at this commit, so the backend compose stack is owned by the environment that runs it. In that stack, set these environment variables on the API service (`__` is the configuration separator):

```text
Seed__Enabled=true
Seed__DemoPassword=<demo-password>
Seed__AllowedDatabaseHosts__0=postgres
Public__AppBaseUrl=<public app origin>
Cors__AllowedOrigins__0=https://cafehub-eight.vercel.app
Provisioning__Worker__Enabled=true
Ai__MenuImport__Provider=Fake
```

Do not set `Seed__AllowInProduction=true` in a local Development compose stack: the environment override is only for a host that must stay named `Production`.

Keep the API and PostgreSQL on the same compose network so the Master host is `postgres`; the default `Seed:AllowedDatabaseHosts` already contains it. Run the same `POST /api/v1/admin/dev/seed` command after the API is healthy and the provisioning worker has started.

### Reset by recreating the volumes

The seed is additive and never deletes. For a clean demo, remove the database volumes and recreate them:

```bash
docker compose down -v
docker compose up -d
dotnet ef database update --context MasterDbContext --project src/CafeHub.Infrastructure --startup-project src/CafeHub.WebApi
```

Then run the seed again. Locally, drop and recreate the Master and tenant databases instead of the compose volumes.

Disable the seed after use (`Seed:Enabled=false`) so the endpoint disappears.

## Demo accounts

Every account below uses `Seed:DemoPassword`.

| Cafe | Email | Role |
|---|---|---|
| `demo-nagma` / `demo-qamar` | `owner@demo-<cafe>.test` | Owner |
| `demo-nagma` / `demo-qamar` | `manager@demo-<cafe>.test` | Manager |
| `demo-nagma` / `demo-qamar` | `captain@demo-<cafe>.test` | Captain |
| `demo-nagma` / `demo-qamar` | `cashier@demo-<cafe>.test` | Cashier |
| `demo-nagma` / `demo-qamar` | `barista@demo-<cafe>.test` | Barista |
| `demo-nagma` / `demo-qamar` | `head.barista@demo-<cafe>.test` | Head of Barista (plus a personal `cafe.inventory.manage` grant) |

Use `demo-nagma` for the Free WiFi and QR attendance cafe; use `demo-qamar` for the Paid WiFi, device attendance, and WiFi-only order flows.

## Flows to try

1. **Guest QR and menu**: open a `qrUrl` from the summary, then browse `GET /t/{slug}/api/v1/guest/qr/{code}/menu`.
2. **Guest order**: submit an order from the QR page, then follow `GET /t/{slug}/api/v1/guest/orders/{publicReference}`.
3. **Staff feed**: sign in as `manager@demo-...` and accept or reject the pending order in `GET /t/{slug}/api/v1/orders`.
4. **Bill and receipt**: open `GET /t/{slug}/api/v1/bills`, collect a cash payment, close the bill, and read `GET /t/{slug}/api/v1/receipts/{receiptId}` or the guest receipt.
5. **InstaPay proof**: submit a proof against a guest bill reference, then confirm or reject it as the cashier. The summary contains a pending and a rejected example.
6. **Refunds**: open a guest bill, request a refund on its confirmed payment, and review the four statuses in `GET /t/{slug}/api/v1/refund-requests`.
7. **WiFi**: open the Qamar WiFi QR and voucher examples; buy a package as a guest and read the issued code as staff.
8. **Attendance**: QR scans exist for Nagma; device events exist for Qamar. Read `GET /t/{slug}/api/v1/attendance/history`.
9. **Printing**: open `GET /t/{slug}/api/v1/branches/{branchId}/print-jobs` to see succeeded, failed, and queued jobs. The connector key is shown only in the seed run response.
10. **Dashboard and insights**: sign in as the owner and open `GET /t/{slug}/api/v1/dashboard` and `GET /t/{slug}/api/v1/insights`.

Ready-to-run requests are in `docs/seed-requests.http`.

## Simulated features

- Payments use `Payments:Provider=Mock`; no real card or wallet is charged.
- Menu extraction uses `Ai:MenuImport:Provider=Fake`; extracted rows are deterministic and not OCR output.
- Notifications use the logging provider and send nothing.
- AI insights and discovery stay on their deterministic `None` providers.
- Print jobs and attendance records are created through their normal use cases; no physical printer, connector, or fingerprint device is run by this repository.
- Table and WiFi QR links use `Public:AppBaseUrl`; the frontend must serve the corresponding `/t/{slug}/q/{code}` and `/t/{slug}/w/{code}` routes.

## Safety

- The run is refused while `Seed:Enabled` is false, in `Production` unless `Seed:AllowInProduction` is true, and when the Master database host is not in `Seed:AllowedDatabaseHosts`.
- The host is parsed and compared, never logged or returned.
- Logs contain step names and counts only. The demo password and the creation-only keys appear only in the explicit run response.
- The seed uses the existing commands and queries; it does not write tables directly.
