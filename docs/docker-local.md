# Local Docker and Compose environment

This repository ships a two-file Compose setup for local development and an API-only mode for testing against an existing database:

- `docker-compose.yml` runs only the `api` service. It builds the Dockerfile `runtime` target, reads `${API_ENV_FILE:-.env}`, publishes the API on loopback only (`127.0.0.1:${API_HOST_PORT:-5089}:8080`), mounts the media volume at `/private/media`, and gates its Compose healthcheck on `/health/ready`.
- `docker-compose.local-db.yml` adds the official `postgres:18` service on loopback only (`127.0.0.1:${PG_HOST_PORT:-55433}:5432`), a named `postgres_data` volume, and a one-shot `migrate` service. The `api` service waits for `postgres` to be healthy and for `migrate` to complete successfully.
- `.env.example` lists every application setting from the configuration audit except the three rows noted below, plus `RequestLimits__UploadMaxBodyBytes`, and separates Compose-only variables at the end. It contains no working secrets.

The production VPS deployment with a TLS-terminating reverse proxy is a later story and is not part of this setup. The VPS-test mode here is only the API container pointed at an existing test database.

## Prerequisites

- Docker Engine with Compose v2 or newer (verified locally with Docker 29.8.0 and Compose v5.5.1).
- Ports `5089` and `55433` free on `127.0.0.1`, or override `API_HOST_PORT` and `PG_HOST_PORT` in `.env`.
- `pg_restore` and `psql` on the host only for the database-only backup/restore and inspection commands below.

## First-time local setup

Copy the template and replace every placeholder with local-only values:

```powershell
Copy-Item .env.example .env
```

```bash
cp .env.example .env
```

`.env` and `.env.*` are ignored by git; `.env.example` is the only tracked template. Never commit real credentials, production values, or working secrets. If you change `POSTGRES_USER` or `POSTGRES_DB`, update the matching `Username=` and `Database=` values in the connection strings too.

### Generate a local-only secret

Each command prints one value; run it once per secret and paste the output into `.env`. Do not reuse production values.

**Local DB password** (also set as `POSTGRES_PASSWORD`). Hex is used so the value is safe unquoted in Npgsql connection strings. Replace `<local-db-password>` in `POSTGRES_PASSWORD` and in all three connection strings (`ConnectionStrings__Master`, `Provisioning__AdminConnectionString`, `Provisioning__SchemaInitializer__AdminConnectionString`) with the same value:

```powershell
$bytes = New-Object byte[] 24
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
-join ($bytes | ForEach-Object { $_.ToString('x2') })
```

```bash
openssl rand -hex 24
```

**`Jwt__SigningKey`**: the app requires at least 32 UTF-8 bytes (`src/CafeHub.Infrastructure/Authentication/JwtOptions.cs:11,43-47`). Base64 of 32 random bytes is 44 ASCII bytes and is accepted. Replace `<generate-local-jwt-signing-key>`:

```powershell
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
[Convert]::ToBase64String($bytes)
```

```bash
openssl rand -base64 32
```

**`Provisioning__CredentialMasterKey`**: the binder requires base64 that decodes to at least 32 bytes (`src/CafeHub.Infrastructure/Provisioning/TenantDatabaseCreatorOptionsBinder.cs:7,38-52`). Replace `<generate-local-credential-master-key>`:

```powershell
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
[Convert]::ToBase64String($bytes)
```

```bash
openssl rand -base64 32
```

**Web push VAPID keys (`WebPush__Vapid__*`)**: optional. Leave all three unset or empty to disable web push; registration then returns `503`. To enable it, generate one key pair and paste the values:

```bash
npx web-push generate-vapid-keys
```

Set `WebPush__Vapid__PublicKey` to the generated Public Key, `WebPush__Vapid__PrivateKey` to the generated Private Key, and `WebPush__Vapid__Subject` to a `mailto:` address or an HTTPS URL. Set all three or none; partial or invalid values stop startup without echoing the values. Never commit the private key. The frontend needs a service worker for `push` events and must call `DELETE /t/{slug}/api/v1/me/push-subscriptions/{id}` on logout.

`PlatformSeed__SuperAdminPassword` and `Seed__DemoPassword` stay empty in `.env.example`. If you deliberately enable those features, generate local-only passwords that satisfy the password policy; the seed's Production guard and host allow-list remain in force.

### Required settings and local defaults

| Setting | Required? | Where its value comes from | Who sets it |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Required (set explicitly; framework default is `Production`) | `.env` sets `Development`; non-Development changes HTTPS, OpenAPI, mock-payment, and seed guards | Developer locally; operator in a deployed environment |
| `Public__AppBaseUrl` | Required (all environments) | `.env.example` uses `http://localhost:8080`; Development allows HTTP loopback, Production requires an HTTPS origin with no path, query, or trailing slash. This is the public frontend origin embedded in QR links, not the API listen address | Developer locally; operator for each deployed frontend origin |
| `TenantDatabases__Host` | Required (all environments) | `postgres` in the local Compose network; an external host for VPS-test. Never use the published loopback port's host for container-to-container traffic | Developer for local Compose; operator for other environments |
| `ConnectionStrings__Master` | Required for requests (including `/health/live`) and database work | Built from the generated `POSTGRES_PASSWORD`, `Host=postgres;Port=5432;Database=cafehub_master;Username=cafehub` locally; a secret store/operator value elsewhere | Developer locally; operator/secret store in deployed environments |
| `Jwt__Issuer` | Required for requests (including `/health/live`) | Non-secret local label in `.env` (for example `cafehub-local`) | Developer locally; operator elsewhere; must match token issuer expectations |
| `Jwt__Audience` | Required for requests (including `/health/live`) | Non-secret local label in `.env` (for example `cafehub-local-api`) | Developer locally; operator elsewhere |
| `Jwt__Tenant__Audience` | Required for requests (including `/health/live`) | Non-secret local label in `.env`; must differ from `Jwt__Audience` | Developer locally; operator elsewhere |
| `Jwt__SigningKey` | Required (secret) | Generated local-only value from the command above; at least 32 UTF-8 bytes | Developer locally; operator/secret store elsewhere; never committed |
| `Provisioning__AdminConnectionString` | Required for any tenant request and for provisioning (secret) | Local `Host=postgres;Port=5432;Database=postgres;Username=cafehub;Password=<generated local DB password>`; the local role is the `postgres:18` superuser and can create databases and roles. Local-only | Developer locally; operator/secret store elsewhere; same server and port as the schema initializer connection |
| `Provisioning__CredentialMasterKey` | Required for any tenant request and for provisioning (secret) | Generated base64 key from the command above; must decode to at least 32 bytes | Developer locally; operator/secret store elsewhere; must never change once tenant databases exist |
| `POSTGRES_PASSWORD` | Compose-only (secret when local) | Same generated local DB password used in the connection strings above; required by the official `postgres:18` entrypoint | Developer locally |
| `Provisioning__SchemaInitializer__AdminConnectionString` | Conditional (provisioning) (secret) | Same local server/port/role/database target as `Provisioning__AdminConnectionString`; must match its host and port | Developer locally; operator elsewhere; local-only admin credentials |
| `Provisioning__Worker__Enabled`, `Upgrades__Worker__Enabled` | Conditional | `.env.example` sets both `false`. `docker-compose.local-db.yml` overrides both to `true` for the local `api` only, so local provisioning and tenant upgrade runs work against loopback Postgres. Never enable them against a shared or production database | Developer; Compose override is local-only |
| `Seed__Enabled` | Optional | `.env.example` keeps `false`; `docker-compose.local-db.yml` also sets `false` | Developer; keep false unless intentionally seeding a disposable local database |
| `PlatformSeed__SuperAdminEmail`, `PlatformSeed__SuperAdminPassword` | Conditional (first Super Admin on a fresh Master database) | Empty in `.env.example`; leave empty unless bootstrapping a fresh Master database | Developer consciously; operator only when creating the first Super Admin |
| `Database__ApplyMasterMigrationsOnStartup` | Optional | `.env.example` keeps `false`; local Compose uses the one-shot `migrate` service instead | Developer; the application option exists but is not used by this stack |
| `WebPush__Vapid__Subject`, `WebPush__Vapid__PublicKey`, `WebPush__Vapid__PrivateKey` | Optional (all three or none) | Empty in `.env.example`; generate local keys with `npx web-push generate-vapid-keys` | Developer locally; operator/secret store elsewhere; never commit the private key |

## Commands

All commands are run from the repository root. Use one project name per mode so containers, networks, and volumes stay separate.

### Local full stack: project `cafehub-local`

This mode uses both Compose files. `postgres` starts first, `migrate` applies Master migrations and exits, then `api` starts.

```powershell
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml config
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml up -d --build
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml ps
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml logs -f api
```

```bash
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml config
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml up -d --build
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml ps
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml logs -f api
```

Check readiness on the loopback API port:

```powershell
Invoke-WebRequest http://127.0.0.1:5089/health/ready
```

```bash
curl -i http://127.0.0.1:5089/health/ready
```

Stop and reset:

```powershell
# Stop containers; keep named volumes.
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml down

# Reset: remove containers plus local DB and media volumes (destroys local data).
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml down -v --remove-orphans
```

```bash
# Stop containers; keep named volumes.
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml down

# Reset: remove containers plus local DB and media volumes (destroys local data).
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml down -v --remove-orphans
```

### API-only VPS-test mode: project `cafehub-vps-test`

This mode uses only `docker-compose.yml` and a separate ignored env file (copy `.env.example` to `.env.vps-test` and fill in the target database and environment-specific values). It does not start a local database or a migration container; apply Master migrations to that target database with its own approved procedure before starting the API. `--env-file .env.vps-test` supplies Compose interpolation (for example `API_HOST_PORT`), and `API_ENV_FILE` selects the same file for the container, so `.env` is not read in this mode.

PowerShell:

```powershell
Copy-Item .env.example .env.vps-test
$env:API_ENV_FILE = ".env.vps-test"
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml config
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml up -d --build
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml ps
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml logs -f api

# Stop and reset this project's containers/media volume; the external database is not touched.
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml down
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml down -v --remove-orphans
Remove-Item Env:API_ENV_FILE
```

Bash:

```bash
cp .env.example .env.vps-test
export API_ENV_FILE=.env.vps-test
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml config
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml up -d --build
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml ps
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml logs -f api

# Stop and reset this project's containers/media volume; the external database is not touched.
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml down
docker compose --env-file .env.vps-test -p cafehub-vps-test -f docker-compose.yml down -v --remove-orphans
unset API_ENV_FILE
```

## Production differences

`ASPNETCORE_ENVIRONMENT` unset defaults to `Production`, so always set it explicitly in an env file. Compared with local Development:

- `Public__AppBaseUrl` must be an absolute HTTPS origin; HTTP loopback is accepted only in Development.
- Production applies HTTPS redirection and HSTS (`Transport__Hsts__*`); behind a TLS-terminating proxy enable `Transport__ForwardedHeaders__Enabled=true` and set `KnownProxies`/`KnownNetworks` explicitly.
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` is a framework-level production-proxy shortcut that trusts forwarded headers from any source. Do not set it locally; prefer the application's `Transport__ForwardedHeaders__*` settings.
- OpenAPI (`/openapi/v1.json`, `/swagger`, and the root redirect) is hidden outside Development unless `OpenApi__ExposeOutsideDevelopment=true`.
- Mock payments are refused outside Development unless `Payments__Mock__AllowOutsideDevelopment=true`; set that only for a test host that still needs Mock payments, and keep it `false` before a real provider.
- The development seed is refused in a host literally named `Production` unless `Seed__AllowInProduction=true`; keep it `false` locally and only opt in for a deliberate demo host. Unknown environment names skip the seed Production guard while still enforcing HTTPS; avoid them.
- User Secrets are loaded only in Development; deployed hosts use environment variables or the host secret store.

## Master migrations and database startup

The existing Master migration procedure is the EF Core `MasterDbContext` migration path (`dotnet ef database update --context MasterDbContext --project src/CafeHub.Infrastructure --startup-project src/CafeHub.WebApi`). The local stack packages the same procedure as a migration bundle built in the Dockerfile `migrate` target:

- The `migrations` build stage runs `dotnet ef migrations bundle --context MasterDbContext` in Release during image build.
- The `migrate` runtime stage uses the ASP.NET runtime image (no SDK) and runs the bundle with `ConnectionStrings__Master` from the env file. It applies all Master migrations in order, then exits; `api` waits for `service_completed_successfully`.
- No new SQL scripts are authored for this step. Tenant databases are not part of the Master migration step: the provisioning worker creates tenant databases and applies Tenant migrations during provisioning, and the tenant upgrade mechanism applies later tenant migrations.
- `Database__ApplyMasterMigrationsOnStartup` exists in the app and stays `false` in `.env.example`; the Compose stack does not rely on it. Do not set it true against a shared or production database.

The image's Dockerfile `HEALTHCHECK` remains `GET /health/live`. Compose overrides the API healthcheck to `GET /health/ready` so startup waits for the Master database probe. `/health/live` is not isolated from the request pipeline: every request passes `TenantResolutionMiddleware` (whose dependency-injected parameters construct the Master `DbContext`) and authentication (which binds the JWT options), so `/health/live` returns 500 unless the seven request/startup values are configured: `Public__AppBaseUrl`, `TenantDatabases__Host`, `ConnectionStrings__Master`, and the four JWT settings (`Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`, `Jwt__Tenant__Audience`). `/health/ready` is the deployment gate; fixing the liveness middleware placement is out of scope for this story.

## Local PostgreSQL, backups, and database-only work

The local database is the official `postgres:18` image with a named `postgres_data` volume mounted at `/var/lib/postgresql` (PostgreSQL 18's declared volume; its `PGDATA` is `/var/lib/postgresql/18/docker`). Both published ports are bound to loopback only.

Start only the database (for restore or inspection without the API or migration container):

```powershell
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml up -d postgres
```

```bash
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml up -d postgres
```

`pg_restore` a custom-format dump through the published loopback port (`55433` by default; adjust if `PG_HOST_PORT` changed). Keep dump files outside the repository; no dump files are committed. Connection strings above prompt for the local password rather than embedding it:

```powershell
pg_restore --dbname="host=127.0.0.1 port=55433 dbname=cafehub_master user=cafehub" --format=custom --no-owner --no-privileges <path-to-dump.backup>
```

```bash
pg_restore --dbname="host=127.0.0.1 port=55433 dbname=cafehub_master user=cafehub" --format=custom --no-owner --no-privileges <path-to-dump.backup>
```

Use `--no-owner --no-privileges` only when the dump's roles do not exist locally; otherwise omit those flags so ownership and grants restore as recorded. After a restore, start the full stack so any pending Master migrations run, or stop the API while restoring.

Inspect with `psql` through the same published port:

```powershell
psql "host=127.0.0.1 port=55433 dbname=cafehub_master user=cafehub" -c "\dt"
```

```bash
psql "host=127.0.0.1 port=55433 dbname=cafehub_master user=cafehub" -c "\dt"
```

### Tenant connection derivation and Master registry rows

The running API connects to tenant databases through the same container network, not the published host port: `TenantDatabases__Host=postgres`, `TenantDatabases__Port` defaults to `5432`, and `RegistryTenantConnectionResolver` combines that host/port with the tenant slug database name, derived application role, and derived password (`src/CafeHub.Infrastructure/Tenancy/RegistryTenantConnectionResolver.cs:50-69`). The Master `tenant_databases` rows do not embed a host or port; they store only `secret_reference`, status, `schema_migration_id`, and audit fields (`src/CafeHub.Domain/Tenants/TenantDatabase.cs`, `TenantDatabaseConfiguration.cs:21-29`).

The local provisioning admin connection strings must target the same host and port (`postgres:5432`) and use a role that can create databases and roles: the local Compose `cafehub` superuser does. This is local-only; production provisioning uses least-privilege credentials and a secret store.

### Credential master key, Master restores, and test accounts

`Provisioning__CredentialMasterKey` does **not** encrypt or decrypt Master database values, including `tenant_databases.secret_reference`. The reference is a non-secret deterministic identifier (`v1-<tenantId:N>`, or legacy `v1`) accepted by `src/CafeHub.Domain/Tenants/TenantDatabaseCredentialReference.cs:8,10-17,40-45`. The key derives each tenant role password with HMAC-SHA256 over `tenant-db:<tenantId>` (`src/CafeHub.Infrastructure/Provisioning/HmacTenantCredentialDeriver.cs:9-29`), used when creating tenant roles (`TenantDatabaseCreator.cs:61-66`) and when resolving connections (`RegistryTenantConnectionResolver.cs:56-66`). No other environment setting encrypts or decrypts Master values.

Consequence: if you restore a Master dump that was created with a different `CredentialMasterKey`, the existing tenant database roles still have passwords derived from the original key, while the API derives passwords with the new key. Existing tenant connections then fail authentication until the original key is restored or the tenant role passwords are reset via the provisioning/credential process. Reuse the original key when restoring a Master dump; replacing it is irreversible once tenants exist.

Test and demo accounts are not environment settings. They live in the restored Master and tenant databases (or are created by the explicitly enabled development seed / first Super Admin bootstrap on a fresh database). Restoring a database restores its accounts; `.env` does not create or override them.

## Media volume

`Program.cs` computes the media root as `<content root>/../private/media` (inside the container, `/private/media`) and overwrites `Media:RootPath`, so `Media__RootPath` is intentionally not set in `.env.example`. The `api` service mounts the named `media_data` volume there for the default `Local` provider. The image base was verified as Ubuntu 24.04.5 LTS (`mcr.microsoft.com/dotnet/aspnet:10.0`, not Debian), with full globalization (`libicu74`) and timezone UTC.

Local upload URLs require `Media__Local__SigningKey` (secret, at least 32 characters); generate a local-only value with `openssl rand -base64 32` or the PowerShell random-bytes snippet above and place it in `.env`. To use an S3-compatible provider instead, set `Media__Provider=S3` and the `Media__S3__*` variables documented in `docs/media-storage.md`; the local media volume is then unused.

Copy files in or out through the running `api` container (back up and inspect; media files use opaque storage keys):

```powershell
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml cp .\local-file api:/private/media/
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml cp api:/private/media/local-file .\restored-file
```

```bash
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml cp ./local-file api:/private/media/
docker compose -p cafehub-local -f docker-compose.yml -f docker-compose.local-db.yml cp api:/private/media/local-file ./restored-file
```

Copy entire directories with `api:/private/media` and `./media-backup` as source/target.

## Local-only warnings

- The local `api` override enables the provisioning and tenant upgrade workers against the loopback database. Never combine `docker-compose.local-db.yml` with a shared, VPS, or production database env file; use API-only mode for external test databases.
- Do not expose the loopback-published API or PostgreSQL ports beyond `127.0.0.1`.
- `down -v` destroys the project's local volumes; `postgres_data` and `media_data` persist across an ordinary `down`/`up`.
- Keep `.env`, `.env.*` (other than `.env.example`), backup dumps, and real secrets out of git.

## Settings intentionally not in `.env.example`

- `ConnectionStrings__TenantDesignTime` (audit #7): design-time EF tooling only, never read by the running app.
- `TenantConnections__<secretReference>` (audit #12): obsolete legacy prefix with no registered runtime resolver.
- `Media__RootPath` (audit #63): code-owned; `Program.cs` computes and overwrites it to `<content root>/../private/media`.
- `RequestLimits__UploadMaxBodyBytes` is included despite being missing from the audit inventory because code reads it (`src/CafeHub.WebApi/Security/RequestLimitsOptions.cs:11,20,34-37`, `RequestLimitsOptionsBinder.cs:20`; default `6291456`, range `1024-33554432`).
