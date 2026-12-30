# Run guide

This document explains how to run the CafeHub backend locally, from prerequisites through the journey from admin login to a working cafe. All steps use only configuration names that exist in `src/CafeHub.WebApi/appsettings.template.json` and `CafeHub.Infrastructure.ConfigurationKeys`. Secret names are shown; secret values are placeholders only.

## Prerequisites

- .NET 10 SDK, pinned by `global.json` (currently 10.0.401, `rollForward: latestFeature`): check with `dotnet --list-sdks`
- Git
- The global `dotnet-ef` tool at the same version as, or newer than, the EF Core packages (currently 10.0.13): needed only for migrations
  ```bash
  dotnet tool install --global dotnet-ef
  # or update an existing installation
  dotnet tool update --global dotnet-ef
  ```
- PostgreSQL — needed only later for database work; not needed to build or test

## Clone and open

```bash
git clone https://github.com/Cafe-Sass/CafeHub-Backend.git
cd CafeHub-Backend
```

Open the repository with an editor; the SDK is pinned by `global.json` and the classic `CafeHub.Backend.sln` sits at the root.

## Local configuration

No credential is ever committed. Copy the placeholder values from `src/CafeHub.WebApi/appsettings.template.json` and set the real values locally. Setting names equal the constants in `CafeHub.Infrastructure.ConfigurationKeys`. Secrets are needed only for database work (running the API or migrations), not for building or testing.

User secrets (run from the repository root; `<...>` are placeholders):

```bash
dotnet user-secrets set "ConnectionStrings:Master" "<master-connection-string>" --project src/CafeHub.WebApi
dotnet user-secrets set "ConnectionStrings:TenantDesignTime" "<tenant-design-time-connection-string>" --project src/CafeHub.WebApi
dotnet user-secrets set "TenantDatabases:Host" "<postgres-host>" --project src/CafeHub.WebApi
dotnet user-secrets set "TenantDatabases:Port" "5432" --project src/CafeHub.WebApi
dotnet user-secrets set "TenantDatabases:SslMode" "Prefer" --project src/CafeHub.WebApi
dotnet user-secrets set "TenantDatabases:MaxPoolSize" "10" --project src/CafeHub.WebApi
dotnet user-secrets set "Jwt:Issuer" "<jwt-issuer>" --project src/CafeHub.WebApi
dotnet user-secrets set "Jwt:Audience" "<jwt-audience>" --project src/CafeHub.WebApi
dotnet user-secrets set "Jwt:SigningKey" "<jwt-signing-key>" --project src/CafeHub.WebApi
```

Equivalent environment variables (`__` is the level separator):

```text
ConnectionStrings__Master
ConnectionStrings__TenantDesignTime
TenantDatabases__Host
TenantDatabases__Port
TenantDatabases__SslMode
TenantDatabases__MaxPoolSize
Jwt__Issuer
Jwt__Audience
Jwt__SigningKey
Public__AppBaseUrl
```

Set `Public__AppBaseUrl` to the public app origin before starting the API. Use an HTTPS origin for deployed environments and HTTP loopback only in Development. The app serves `/t/{slug}/q/{code}` and calls the guest resolver. Before issuing stickers, verify that the proxy, access logs, app analytics, and trace exporters suppress the raw URL and response body for QR routes. Use route templates for telemetry and keep EF and Npgsql parameter values and PostgreSQL error detail disabled.

Tenant connection strings are assembled at runtime from the validated tenant registry record and the shared provisioning credential derivation. The `TenantDatabases` values come from User Secrets locally and environment variables in deployed environments. Configure `TenantDatabases:SslMode` as `Require` or stronger in deployed environments; `Prefer` is the local default for development PostgreSQL instances without TLS.

The `Jwt:SigningKey` must be at least 32 bytes when UTF-8 encoded. It comes from User Secrets locally and from an environment variable in deployed environments; it is never written to a tracked file, logged, or returned. Issuer, audience, and lifetime are validated at startup and the host refuses to start when they are missing or weak.

## Verify (identical to CI)

Run from the repository root, in this order — the same commands as `.github/workflows/ci.yml`:

```bash
dotnet restore CafeHub.Backend.sln
dotnet format CafeHub.Backend.sln --verify-no-changes --no-restore
dotnet build CafeHub.Backend.sln --no-restore --configuration Release
dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --no-build --configuration Release --verbosity normal --logger "trx;LogFileName=unit-tests.trx" --results-directory TestResults
```

The `dotnet test` flags after `--no-build` produce a TRX report exactly as CI does; the same test command without those flags also works locally. `TestResults/` is gitignored.

## Local PostgreSQL setup

PostgreSQL setup commands are described in `database/postgresql-commands.md` (database conventions reference). The `TenantDesignTime` connection string is required only for EF Core design-time tooling (migrations) and is never used at runtime.

The operator commands and the manual tenant-isolation script live in `database/postgresql-commands.md`; naming and review conventions live in `architecture/database-conventions.md` and `architecture/database-schema-decisions.md`.

## Migrations

Migration conventions, contexts, commands, and the design-time connection contract are in `architecture/database-schema-decisions.md`. The repository holds 14 Master migrations and 45 Tenant migrations. `database/scripts` contains 51 SQL files: a matching script for 48 of those migrations and three check or backfill scripts (`CheckMenuCategoriesCollation`, `CheckTask47ProductRemediation`, `NormalizeTenantUserEmail.Backfill`). The other 11 migrations have no separate script and are applied only through their EF Core migration; a new migration still gets a matching script under `database/scripts` as described below.

Apply the Master schema to the Master database:

```bash
dotnet ef database update --context MasterDbContext --project src/CafeHub.Infrastructure --startup-project src/CafeHub.WebApi
```

A tenant database is created and brought to the current schema by the provisioning worker, which applies the Tenant migrations to the new database. An existing tenant database is brought forward by a queued upgrade run instead of a manual command: `POST api/v1/admin/tenants/{tenantId:guid}/schema-upgrades` queues the run and the `Upgrades:Worker` hosted service applies it (see `architecture/api-and-configuration-reference.md` for the responses and the worker options). The upgrade run is leased, recorded in the Master database, and emits `cafehub.tenant_upgrades.completed`, so two runs for one tenant cannot overlap.

To add a migration, use `dotnet ef migrations add <Name> --context MasterDbContext` or `--context TenantDbContext` with the project and startup project above, then add the matching script under `database/scripts`. A new Tenant table or column needs its ERD amendment in the same change.

## Run the API

```bash
dotnet run --project src/CafeHub.WebApi
```

It starts and listens (launch profile `http` binds `http://localhost:5088`). Local secrets are not required for start-up; connection strings are resolved lazily when database work is actually exercised, and a missing setting then fails closed with a clear exception naming the missing key.

## Container image

Build from the repository root, passing the commit the image contains:

```bash
docker build \
  --build-arg VCS_REF="$(git rev-parse --short HEAD)" \
  --tag cafehub-api:local .
```

The Dockerfile builds with `mcr.microsoft.com/dotnet/sdk:10.0`, publishes in Release without an app host, and runs the publish output on `mcr.microsoft.com/dotnet/aspnet:10.0` as the image's non-root `app` user. Project files are copied before the source, so a source-only change reuses the restore layer.

Run it with the settings as environment variables (`__` separates sections):

```bash
docker run --rm -p 8080:8080 \
  -e ConnectionStrings__Master="<master-connection-string>" \
  -e Jwt__Issuer="<jwt-issuer>" \
  -e Jwt__Audience="<jwt-audience>" \
  -e Jwt__SigningKey="<jwt-signing-key>" \
  -e Public__AppBaseUrl="<https-public-app-origin>" \
  -v cafehub-media:/private/media \
  cafehub-api:local
```

The container listens on `http://+:8080`; the image healthcheck calls `GET /health/live`, and `GET /health/ready` checks the Master database (returning `503` when it is unreachable). Every request, including health probes, passes tenant resolution, so `ASPNETCORE_ENVIRONMENT`, `Public:AppBaseUrl`, `TenantDatabases:Host`, `ConnectionStrings:Master`, the four JWT values, `Provisioning:AdminConnectionString`, and `Provisioning:CredentialMasterKey` must be set for `/health/live` to answer `200`. The media volume is mounted at `/private/media`, the path `Program.cs` computes as `<content root>/../private/media`; `Media:RootPath` (`Media__RootPath`) is never set because the code overwrites any configured value. No secret is baked into the image: required settings come from the environment, and a missing or weak one stops the host with the existing validation message.

## Provisioning worker

The provisioning worker creates tenant databases and provisions cafes from approved onboarding requests. Run it from the host (it is a hosted service registered in `CafeHub.Infrastructure`). Run it twice with no duplicates to verify idempotency (see the final verification report for the observed result).

## Development seed

The development seed is opt-in, local by default, and refuses to run in `Production` unless `Seed:AllowInProduction=true`; it also refuses a database host that is not in the allow-list. Enable it with user secrets (no value is committed):

```bash
dotnet user-secrets set "Seed:Enabled" "true" --project src/CafeHub.WebApi
dotnet user-secrets set "Seed:DemoPassword" "<demo-password>" --project src/CafeHub.WebApi
```

`Seed:DemoPassword` must satisfy the standard password policy and is returned only in the seed run's own response, never written to a log. `Seed:AllowedDatabaseHosts` defaults to `localhost`, `127.0.0.1`, `postgres`, and `host.docker.internal`; the `Host` of `ConnectionStrings:Master` must match one entry. `Seed:Profile` accepts only `Small`.

Start the API, sign in as the Super Admin, and run `POST api/v1/admin/dev/seed`. The response is the run summary
(`SeedRunResponse`: summary, demo password, and creation-only keys); `GET api/v1/admin/dev/seed/summary` returns the last
completed run without secrets. Both endpoints return 404 while seeding is disabled. Logs contain step names and counts
only. The run also needs `Provisioning:Worker:Enabled=true` and `Ai:MenuImport:Provider=Fake`, waits up to
`Seed:ProvisioningTimeoutSeconds` per cafe, and fills menu, inventory, banners, and 14 days of operational history. The
accounts, flows, compose notes, and volume reset are in `docs/seed-guide.md`; ready-made requests are in
`docs/seed-requests.http`.

## Journey: admin login to a working cafe

The real order of operations, from platform setup to a working tenant cafe:

1. Create the databases (Master and the first tenant database).
2. Apply Master migrations.
3. Set secrets (user secrets or environment variables as listed above).
4. Start the host (`dotnet run --project src/CafeHub.WebApi`); the first Super Admin is seeded.
5. Admin login: `POST api/v1/admin/auth/login`.
6. Admin refresh, logout, and `me`: `POST api/v1/admin/auth/refresh`, `POST api/v1/admin/auth/logout`, `GET api/v1/admin/me`.
7. Create a plan: `POST api/v1/admin/plans`.
8. Register an owner: `POST api/v1/onboarding/requests`.
9. Pay: `POST api/v1/onboarding/requests/{id}/payments` with an `Idempotency-Key` header.
10. Approve: `POST api/v1/admin/onboarding-requests/{id}/approve`.
11. Run the provisioning worker.
12. Check status: `GET api/v1/onboarding/requests/{id}/status`.
13. Owner login on `/t/{slug}`: `POST t/{slug}/api/v1/auth/login`.
14. Tenant refresh, logout, and `me`: `POST t/{slug}/api/v1/auth/refresh`, `POST t/{slug}/api/v1/auth/logout`, `GET t/{slug}/api/v1/me`.
15. Cafe profile: `GET t/{slug}/api/v1/cafe-profile` and `PUT t/{slug}/api/v1/cafe-profile`.
16. Branches: `POST`, `GET`, `GET {id}`, `PUT`, `POST /suspend`, `POST /reactivate`, `POST /retire` on `t/{slug}/api/v1/branches`.

Use placeholder values only; no real emails, passwords, or keys. Cross-tenant attempts (token of cafe A on cafe B) return NotFound by database isolation.

## Journey: tenant operations after the cafe exists

These steps continue from the branch in the journey above and use only routes in `architecture/api-and-configuration-reference.md`. Each step names the permission the caller needs, so the same journey can be run twice: once as the owner and once as a staff member holding only the listed grant.

1. Tables and QR: `POST t/{slug}/api/v1/branches/{branchId}/tables` (or `bulk-add`), then `GET .../tables/{tableId}/qr` and `GET .../tables/qr-sheet` to collect the sticker URLs. `Public:AppBaseUrl` must already be the origin the guests will scan.
2. Menu: categories under `t/{slug}/api/v1/menu/categories`, products under `t/{slug}/api/v1/menu/products` (`cafe.menu.manage`), then per-branch availability under `.../branches/{branchId}/menu/availability/products` and station routing under `.../menu/products/{productId}/station-assignment` (`menu.manage`, `menu.availability`).
3. Menu import from a photo or PDF: `POST t/{slug}/api/v1/menu/imports` (multipart `file`), `POST .../{id}/extract`, review with `GET .../{id}/items`, `PUT`/`DELETE` on one item, then `POST .../{id}/apply` with an `Idempotency-Key` (`cafe.menu.import`). Extraction needs `Ai:MenuImport:Provider` set to `Fake` locally; the default `None` returns `409 MenuImports.ProviderNotConfigured`. To use the extraction service, set `Ai:MenuImport:Provider` to `MenuExtractionApi` and `Ai:MenuImport:Api:BaseUrl` to its URL; it reads JPG, PNG and WebP images only.
4. Inventory: items under `t/{slug}/api/v1/inventory`, a receipt under `POST .../inventory/branches/{branchId}/batches` with an `Idempotency-Key`, a consume or waste under `POST .../branches/{branchId}/inventory/movements` with an `Idempotency-Key`, then `GET .../inventory/stock` and `GET .../inventory/alerts`.
5. Guest order: scan a table QR, submit `POST t/{slug}/api/v1/guest/orders` with an `Idempotency-Key`, poll `GET t/{slug}/api/v1/guest/orders/{publicReference}`, then accept or reject as staff with `POST t/{slug}/api/v1/orders/{orderId}/accept` or `/reject` (`orders.decide`). The assisted path is `POST t/{slug}/api/v1/orders/assisted` (`orders.captain`).
6. Bill, cash, and receipt: `GET t/{slug}/api/v1/bills`, `POST .../bills/{billId}/payments/cash` with an `Idempotency-Key` (`payments.cash.confirm`) until the remaining amount is zero, then `GET .../bills/{billId}/receipt` and `GET t/{slug}/api/v1/receipts/{receiptId}` (`bills.view`). The guest reads its own copy at `GET t/{slug}/api/v1/guest/receipts/{billReference}`.
7. Online payment option: `PUT t/{slug}/api/v1/payment-settings` with the cafe link (`payments.settings.manage`), then a guest submits `POST t/{slug}/api/v1/guest/bills/{billReference}/payment-proofs` and staff confirm or reject with `POST t/{slug}/api/v1/payments/{paymentId}/confirm` or `/reject` (`payments.online.review`). The proof image is streamed from `GET .../payments/{paymentId}/proof`.
8. WiFi: `PUT t/{slug}/api/v1/wifi/settings` to `Paid`, `POST t/{slug}/api/v1/wifi/packages`, `POST .../vouchers/import` with codes (`cafe.wifi.manage`), then `GET .../branches/{branchId}/wifi/qr` for the page and `PUT .../branches/{branchId}/wifi/network` for the SSID (`wifi.manage`). An accepted order with a package line claims one voucher, and `GET t/{slug}/api/v1/wifi/issued` (`wifi.issued.read`) shows the issued codes.
9. Printing: register a printer (`POST .../branches/{branchId}/printers`), set the document routes (`PUT .../branches/{branchId}/print-routes`), register a connector (`POST .../branches/{branchId}/print-connectors`) and keep the returned key once. The external connector then calls `POST t/{slug}/api/v1/connector/print/claim` and reports `.../jobs/{jobId}/succeeded` or `/failed` with `X-Connector-Key`. Staff can cancel or requeue from `GET t/{slug}/api/v1/branches/{branchId}/print-jobs`.
10. Attendance: `PUT t/{slug}/api/v1/attendance/settings` to `Qr` (`cafe.attendance.manage`), `POST .../attendance/branches/{branchId}/qr` to print the token, then a staff member scans with `POST t/{slug}/api/v1/attendance/scan` (`TenantUser`). Device mode registers a fingerprint device, maps its codes, and receives events at `POST t/{slug}/api/v1/connector/attendance/events` with the device key; unmatched events are reviewed through `.../attendance/unmatched` and reprocessed.
11. Promotions: `POST t/{slug}/api/v1/promotions/banners` with a multipart `image`, then `PUT .../banners/order` to fix the order (`cafe.promotions.manage`). The guest sees them at `GET t/{slug}/api/v1/guest/qr/{code}/banners`.
12. Refunds: a guest submits `POST t/{slug}/api/v1/guest/bills/{billReference}/refund-requests` and reads `GET t/{slug}/api/v1/guest/refund-requests/{publicReference}`; staff assign and decide through `t/{slug}/api/v1/refund-requests` (`refunds.view`, `refunds.manage`).
13. Reporting: `GET t/{slug}/api/v1/dashboard`, `/dashboard/leakage`, `/dashboard/{metric}`, and `GET t/{slug}/api/v1/insights` with `from`, `to`, and an optional `branchId` (`reports.view`, `insights.view`).
14. Subscription: `GET t/{slug}/api/v1/subscription` and `/subscription/history`, approve or decline a pending renewal, and set `PUT .../subscription/next-plan` (`subscription.manage`). A platform administrator reads any tenant's state at `GET api/v1/admin/tenants/{tenantId}/subscription`.
15. Platform operations: notification attempts are readable at `GET api/v1/admin/notifications`, and a tenant schema upgrade is queued with `POST api/v1/admin/tenants/{tenantId}/schema-upgrades` (`SuperAdmin`); the upgrade is applied by the `Upgrades:Worker` host.
16. AI service keys: a Super Admin issues a per-cafe key with `POST api/v1/admin/tenants/{tenantId}/ai-keys` and body `{ "name": "AI Service" }`, copies the `key` from that one response, and gives it to the AI service together with the cafe slug. `GET api/v1/admin/tenants/{tenantId}/ai-keys` lists metadata only; `POST .../{keyId}/rotate` returns a new key once, and `POST .../{keyId}/revoke` disables it. The AI service reads `GET t/{slug}/api/v1/ai/branches`, `GET t/{slug}/api/v1/ai/orders`, and `GET t/{slug}/api/v1/ai/menu/items` with the `X-AI-Key` header; `/ai/orders` accepts `status`, `from`, `to`, `branch_id`, `page`, and `pageSize` (default page 1, max 100), and the other two routes accept no query parameters.

## Health, metrics, and logs

`GET health/live` answers without touching a dependency and `GET health/ready` checks the Master database. Both are anonymous and are the only routes outside `api/v1`.

Operational metrics use `System.Diagnostics.Metrics` on the single meter `CafeHub` and are listed with their tags in `architecture/api-and-configuration-reference.md`. Nothing scrapes them from this host: an OpenTelemetry exporter, a scraper, or the hosting platform's collector is an operations decision. Requests carry `X-Correlation-Id` back to the caller; no secret, token, hash, password, guest name, or device id is written to a log or a metric tag.

## What is not covered

- The real data-access isolation boundary is verified by hand; no integration or database-backed tests exist in the repository.
- No payment provider is chosen; the mock provider is used locally (`Payments:Provider` = `Mock`).
- No notification provider is chosen: `Notifications:Provider` accepts only `Log`, which records attempts and sends nothing.
- No AI model is chosen inside this backend: `Ai:Insights` and `Ai:Discovery` accept only the deterministic local values, while `Ai:MenuImport` can also call an external Menu Extraction API.
- The print connector and the fingerprint device are external clients; this repository serves their routes but does not run them, so printing and device attendance can only be exercised end to end with one of those clients.
- No metric exporter, dashboard, or alert rule is added; the `CafeHub` meter is collected by whatever the environment already runs.
- CORS origins and provisioning secrets that each environment must set are open configuration decisions.
