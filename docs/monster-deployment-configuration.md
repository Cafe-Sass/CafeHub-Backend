# MonsterASP deployment configuration

This document is the deployment reference for the CafeHub backend hosted on MonsterASP Shared Hosting with PostgreSQL on the team VPS. It is derived from the current repository code, not from `appsettings.json` alone. Every key below was traced to a binder, an `IConfiguration` read, or a framework registration.

The current MonsterASP deployment is our shared pre-launch/demo environment. It keeps `ASPNETCORE_ENVIRONMENT=Production`, but it is not the final live business environment. Before the real launch the database will be recreated and the demo data removed.

## Inventory summary

- **96 configuration settings** were identified from code (95 ASP.NET Core configuration keys plus `ASPNETCORE_ENVIRONMENT`).
- **10 are always required** for the current deployment to start and authenticate (including `Media:Local:SigningKey` while the default provider is `Local`).
- **21 are conditional**, needed only when a specific feature is enabled (provisioning, workers, payments, forwarded headers, the development seed, or object storage via `Media:Provider=S3`).
- **62 are optional** and already have safe defaults in code.
- **3 of the 96 must not be configured** on MonsterASP (`Media:RootPath`, `ConnectionStrings:TenantDesignTime`, `TenantConnections:<secretReference>`).
- **10 secrets** must be supplied manually; none is stored in the repository.

Counts are for the unique keys in sections 1-9; section 10 repeats the prohibitions instead of adding new keys.

## How configuration is loaded

- ASP.NET Core reads `appsettings.json`, then environment-specific files, then environment variables, then command-line arguments. No `appsettings.Production.json` or `appsettings.Development.json` exists in the repository.
- Environment variables use `__` as the section separator (`Jwt__SigningKey` equals `Jwt:SigningKey`).
- `src/CafeHub.WebApi/appsettings.template.json` is a placeholder file, not a runtime file. Values in it are not shipped defaults; the real defaults are the C# initializers in the options classes.
- Several binders run during host startup and stop the host on an invalid value. Others bind lazily on first use, so a bad value can start cleanly and fail later on the first request that needs it. The **Failure Impact** column states which behaviour applies.
- **The repository does not establish how MonsterASP supplies environment variables.** There is no `web.config`, `Dockerfile`, or publish profile in the repository, and no MonsterASP deployment documentation. Verify in the MonsterASP/Plesk control panel whether environment variables, `web.config` `<environmentVariables>`, or a panel-managed configuration file is the supported mechanism before relying on any name below.

## 1. Required for application startup

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `ASPNETCORE_ENVIRONMENT` | Required | `Production` in the published host (Development only via `launchSettings.json`) | Selects the hosting environment. Drives HTTPS enforcement, OpenAPI exposure, the mock-payment guard, and the seed production guard. | Unset or misspelled: the host behaves as `Production` for HTTPS and seed guards. This is the value that must stay `Production` for the current deployment. | `Production` — keep exactly as today | No |
| `Public:AppBaseUrl` | `Public__AppBaseUrl` | Required | None | Public HTTPS origin used for table QR and WiFi QR links. Parsed by `TableQrLinks.ParseOrigin` before the service container is built. | Host fails to start: `Public:AppBaseUrl must be an absolute HTTPS origin.` | The public HTTPS origin guests scan. **Needs Manual Value — MonsterASP/team** (the deployed frontend origin, no path, query, trailing slash, or credentials) | No |
| `TenantDatabases:Host` | `TenantDatabases__Host` | Required | None (`string.Empty`) | PostgreSQL host used to build every tenant connection string. Resolved explicitly at startup by `Program.cs`. | Host fails to start with `Invalid TenantDatabases configuration: TenantDatabases:Host is required.` | The VPS PostgreSQL host. **Needs Manual Value — VPS** | No |

## 2. Required for authentication and authorization

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Jwt:Issuer` | `Jwt__Issuer` | Required | None (empty) | Issuer for platform admin tokens. | Binder throws when the JWT options are first resolved; admin login and every authenticated platform request fail. | The deployed issuer, e.g. the API origin. **Needs Manual Value — MonsterASP/team** | No |
| `Jwt:Audience` | `Jwt__Audience` | Required | None (empty) | Audience for platform admin tokens. | Same as above. | A stable identifier such as `cafehub-admin`. **Needs Manual Value — team** | No |
| `Jwt:SigningKey` | `Jwt__SigningKey` | Required | None (empty) | HMAC signing key; must be at least 32 UTF-8 bytes. | Binder throws; no token can be issued or validated. | Keep the key currently used by the deployment or rotate deliberately. **Needs Manual Value — secret store** | Yes |
| `Jwt:AccessTokenLifetimeMinutes` | `Jwt__AccessTokenLifetimeMinutes` | Optional | `15` | Platform admin access token lifetime (1–60). | Out-of-range value stops the host when the JWT options bind. | Default unless the team wants a different session length | No |
| `Jwt:ClockSkewSeconds` | `Jwt__ClockSkewSeconds` | Optional | `30` | JWT clock skew tolerance. | Invalid integer stops the host when the JWT options bind. | Default | No |
| `Jwt:Tenant:Audience` | `Jwt__Tenant__Audience` | Required | None (empty) | Audience for tenant (cafe owner/staff) tokens; must differ from `Jwt:Audience`. | Tenant authentication fails when the tenant JWT options bind; cafe logins stop working. | A distinct value such as `cafehub-tenant`. **Needs Manual Value — team** | No |
| `Jwt:Tenant:AccessTokenLifetimeMinutes` | `Jwt__Tenant__AccessTokenLifetimeMinutes` | Optional | `15` | Tenant access token lifetime (1–60). | Out-of-range value fails tenant authentication. | Default | No |
| `RefreshTokens:LifetimeDays` | `RefreshTokens__LifetimeDays` | Optional | `7` | Refresh token lifetime (1–90). | Out-of-range value fails when the refresh-token options bind. | Default | No |
| `Identity:Lockout:MaxFailedAccessAttempts` | `Identity__Lockout__MaxFailedAccessAttempts` | Optional | `5` | Failed Super Admin password attempts before lockout (3–20). | Binds at startup; invalid value stops the host. | Default | No |
| `Identity:Lockout:LockoutMinutes` | `Identity__Lockout__LockoutMinutes` | Optional | `15` | Lockout duration in minutes (1–1440). | Binds at startup; invalid value stops the host. | Default | No |
| `PlatformSeed:SuperAdminEmail` | `PlatformSeed__SuperAdminEmail` | Required | None (empty) | Email of the first Super Admin created by the startup hosted service. When empty the service skips silently. | Without it, no Super Admin exists and the admin area cannot be used. Once the account exists the value may be removed. | The existing Super Admin email. **Needs Manual Value — team** | No (sensitive) |
| `PlatformSeed:SuperAdminPassword` | `PlatformSeed__SuperAdminPassword` | Required when the email is set | None (empty) | Password for the first Super Admin. | If the email is set but the password is missing or rejected by the password policy, host startup throws. | Existing value, or a new strong password on a fresh database. **Needs Manual Value — secret store** | Yes |

Authentication/authorization policies themselves are code-defined (`SuperAdmin`, `PlatformAdmin`, tenant permissions). No configuration key enables or disables them.

## 3. Required for database connectivity

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `ConnectionStrings:Master` | `ConnectionStrings__Master` | Required | None | Master PostgreSQL connection string; must include `Host` for the seed host guard. | Resolved lazily. Startup only fails if the Super Admin seed runs or the ready health check is called. Otherwise every database-backed request fails. | Full Npgsql connection string to the VPS Master database. **Needs Manual Value — VPS** | Yes |
| `TenantDatabases:Port` | `TenantDatabases__Port` | Optional | `5432` | PostgreSQL port for tenant databases. | Invalid value stops the host at startup. | VPS port, normally `5432`. **Verify — VPS** | No |
| `TenantDatabases:SslMode` | `TenantDatabases__SslMode` | Optional | `Prefer` | Npgsql SSL mode for tenant databases. | Invalid value stops the host at startup. | `Require` or stronger when the VPS terminates TLS; match the Master connection string. **Verify — VPS** | No |
| `TenantDatabases:MaxPoolSize` | `TenantDatabases__MaxPoolSize` | Optional | `10` | Npgsql connection pool size per tenant database (1–100). | Invalid value stops the host at startup. | Tune to the VPS `max_connections` and the shared-host request volume. | No |
| `ConnectionStrings:TenantDesignTime` | `ConnectionStrings__TenantDesignTime` | Not used at runtime | None | Design-time connection string for EF Core tenant migrations. | Ignored by the running app. | **Do not configure on MonsterASP.** Needed only on a developer machine running `dotnet ef`. | Yes (outside MonsterASP) |

## 4. Required for multi-tenancy

Tenant connection strings are assembled at runtime from the tenant registry row and a derived credential; they are not stored as one connection string per tenant.

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Provisioning:AdminConnectionString` | `Provisioning__AdminConnectionString` | Conditional | None (empty) | PostgreSQL administrator connection used to create a tenant database and its roles. | Binds lazily. When provisioning runs with it missing, the host stops or the provisioning job fails. Existing tenants can still connect. | VPS admin connection string. **Needs Manual Value — VPS** | Yes |
| `Provisioning:CredentialMasterKey` | `Provisioning__CredentialMasterKey` | Conditional | None (empty) | Base64 key of at least 32 bytes used to derive tenant role passwords. | Binds lazily. Missing or malformed: tenant connections and provisioning fail. | **Must match the key used when the tenant databases were created.** Replacing it makes every derived tenant password wrong. **Needs Manual Value — VPS/secret store** | Yes |
| `Provisioning:SchemaInitializer:AdminConnectionString` | `Provisioning__SchemaInitializer__AdminConnectionString` | Conditional | None (empty) | Administrator connection used to apply the tenant schema during provisioning. | Binds lazily. Missing: new tenant provisioning fails after database creation. | VPS admin connection string (may be the same server/login as above). **Needs Manual Value — VPS** | Yes |
| `TenantConnections:<secretReference>` | `TenantConnections__<secretReference>` | Obsolete — do not set | None | Legacy per-tenant connection lookup used only by `TenantConnectionResolver`, which is not registered in dependency injection. | None at runtime; dead configuration. | **Do not configure.** `RegistryTenantConnectionResolver` is the registered resolver. | Yes if ever reused |

## 5. Required for media and file storage

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Media:RootPath` | `Media__RootPath` | Do not set | Computed | Upload directory. `Program.cs` overwrites this key at startup with `Path.GetFullPath("{ContentRoot}/../private/media")`. | The configured value is ignored. Startup validation for the Local provider runs against the computed path: it must be absolute, outside the content root, and not inside `wwwroot`. | **Do not configure.** Confirm the computed sibling `private/media` directory is writable by the app pool. | No |
| `Media:Provider` | `Media__Provider` | Optional | `Local` | Media provider: `Local` disk or `S3` S3-compatible object storage. Any other value stops startup. | Startup fails on an unknown provider. S3 settings are validated only when this is `S3`. | Default `Local` unless an object store is configured | No |
| `Media:MaxBytes` | `Media__MaxBytes` | Optional | `5242880` (5 MiB) | Maximum accepted upload size (1024–20971520). | Startup fails when the value is outside the range. | Default, unless payment proofs/branding need larger files | No |
| `Media:UploadUrlLifetimeSeconds` | `Media__UploadUrlLifetimeSeconds` | Optional | `300` | Pre-signed upload URL lifetime in seconds (30–900). | Startup fails when the value is outside the range. | Default | No |
| `Media:CleanupIntervalSeconds` | `Media__CleanupIntervalSeconds` | Optional | `60` | Temporary upload cleanup sweep interval in seconds (1–3600). | Startup fails when the value is outside the range. | Default | No |
| `Media:Local:SigningKey` | `Media__Local__SigningKey` | Required while `Media:Provider=Local` | None | Secret HMAC-SHA256 key (at least 32 characters) used to sign Local upload URLs. | Startup fails when missing or shorter than 32 characters; the value is never echoed or logged. | Generate and store as a secret, or switch to `S3` | Yes |
| `Media:S3:Endpoint` | `Media__S3__Endpoint` | Optional for AWS; required for S3-compatible stores | None (AWS endpoint) | Absolute `http` or `https` endpoint for S3-compatible storage (for example SeaweedFS). | Startup fails when set and not an absolute HTTP(S) URL. | Leave empty for AWS S3, or set the object-store endpoint | No |
| `Media:S3:Bucket` | `Media__S3__Bucket` | Required when `Media:Provider=S3` | None | Private bucket name. | Startup fails when empty under `S3`. | Private media bucket | No |
| `Media:S3:Region` | `Media__S3__Region` | Required when `Media:Provider=S3` | None | Signing region. | Startup fails when empty under `S3`. | Bucket region (for example `us-east-1`) | No |
| `Media:S3:AccessKey` | `Media__S3__AccessKey` | Required when `Media:Provider=S3` | None | Object-store access key id. | Startup fails when empty under `S3`. | Store as a secret | Yes |
| `Media:S3:SecretKey` | `Media__S3__SecretKey` | Required when `Media:Provider=S3` | None | Object-store secret access key. | Startup fails when empty under `S3`. | Store as a secret | Yes |
| `Media:S3:ForcePathStyle` | `Media__S3__ForcePathStyle` | Optional | `false` | Use path-style bucket URLs; set `true` for SeaweedFS, MinIO, and most S3-compatible servers. | Startup fails when not a boolean. | `false` for AWS S3; `true` for S3-compatible stores | No |

Local filesystem requirements (when `Media:Provider=Local`): the application writes under the computed `private/media` sibling of the content root, creating subdirectories on demand. The app pool identity needs create/write/delete permission on that tree. It must also be included in backups. Shared-hosting disk quotas apply.

S3 requirements (when `Media:Provider=S3`): keep the bucket private (Block Public Access on, no public ACLs). Guest media remains API-streamed through tenant-scoped logo/banner checks. Browser pre-signed PUTs need bucket CORS allowing only the deployed frontend origin(s), `PUT`, and `Content-Type`; the JSON policy and AWS CLI command are in `docs/media-storage.md`. The background cleanup worker removes expired and re-uploaded temporary objects; confirm copies temporary objects to new final keys, validates size/magic bytes/SHA-256, and deletes the temporary object. Full env-var reference: `docs/media-storage.md`.

## 6. Required for background workers and provisioning

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Provisioning:Worker:Enabled` | `Provisioning__Worker__Enabled` | Conditional | `false` | Runs the provisioning worker in this host. Required for onboarding approval to create tenant databases and for the development seed. | Disabled: approved onboarding requests stay queued forever. Invalid boolean stops the host. | `true` for the demo environment if onboarding/provisioning or the seed must work | No |
| `Provisioning:Worker:PollIntervalSeconds` | `Provisioning__Worker__PollIntervalSeconds` | Optional | `5` | Claim interval (1–300). | Out-of-range value stops the host. | Default | No |
| `Provisioning:Worker:LeaseSeconds` | `Provisioning__Worker__LeaseSeconds` | Optional | `300` | Job lease (30–3600, greater than the poll interval). | Out-of-range value stops the host. | Default | No |
| `Provisioning:Worker:WorkerId` | `Provisioning__Worker__WorkerId` | Optional | `<machine>-<guid>` | Worker identity recorded on claimed jobs. | Generated when unset. | Default, or a stable host name if the platform recycles processes often | No |
| `Provisioning:Retry:MaxAttempts` | `Provisioning__Retry__MaxAttempts` | Optional | `5` | Provisioning attempts before a request is failed (1–20). | Binds lazily; invalid value fails the provisioning path. | Default | No |
| `Provisioning:Retry:BaseSeconds` | `Provisioning__Retry__BaseSeconds` | Optional | `30` | First retry delay (1–3600). | Binds lazily; invalid value fails the provisioning path. | Default | No |
| `Provisioning:Retry:MaxSeconds` | `Provisioning__Retry__MaxSeconds` | Optional | `900` | Retry delay ceiling, not below `BaseSeconds`. | Binds lazily; invalid value fails the provisioning path. | Default | No |
| `Upgrades:Worker:Enabled` | `Upgrades__Worker__Enabled` | Conditional | `false` | Runs the tenant schema upgrade worker. | Disabled: queued schema upgrades are never applied. Invalid boolean stops the host. | `true` when the team queues tenant schema upgrades | No |
| `Upgrades:Worker:PollIntervalSeconds` | `Upgrades__Worker__PollIntervalSeconds` | Optional | `5` | Claim interval (1–300). | Out-of-range value stops the host. | Default | No |
| `Upgrades:Worker:LeaseSeconds` | `Upgrades__Worker__LeaseSeconds` | Optional | `300` | Run lease (30–3600, greater than the poll interval). | Out-of-range value stops the host. | Default | No |
| `Upgrades:Worker:WorkerId` | `Upgrades__Worker__WorkerId` | Optional | `<machine>-<guid>` | Worker identity recorded on a claimed run. | Generated when unset. | Default | No |

Run each worker in one host per environment unless the lease-based claim is the intended scaling mechanism.

## 7. Required for external providers and integrations

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Payments:Provider` | `Payments__Provider` | Optional | `Mock` | Payment provider. Only `Mock` is implemented. | Any other value stops the host at startup. | `Mock` | No |
| `Payments:Mock:Outcome` | `Payments__Mock__Outcome` | Optional | `Succeed` | Deterministic mock outcome. | No startup failure; affects test flows. | `Succeed` for the demo | No |
| `Payments:Mock:AllowOutsideDevelopment` | `Payments__Mock__AllowOutsideDevelopment` | Required while the environment is `Production` and payments are used | `false` | Allows the mock payment gateway outside Development. | Startup succeeds, but the first payment request fails with an invalid-payment-configuration exception when this is false. | `true` for the current Production-named demo. Must become `false` when a real provider replaces the mock. | No |
| `Notifications:Provider` | `Notifications__Provider` | Optional | `Log` | Notification sender. Only `Log` is implemented; it records attempts and sends nothing. | Any other value stops the host at startup. | `Log` | No |
| `Notifications:Retry:MaxAttempts` | `Notifications__Retry__MaxAttempts` | Optional | `3` | Delivery attempts before abandonment (1–10). | Binds lazily; invalid value fails notification dispatch. | Default | No |
| `Notifications:Retry:RetryDelaySeconds` | `Notifications__Retry__RetryDelaySeconds` | Optional | `60,300,1800` | Comma-separated retry delays (one per retry, 1–86400, strictly growing). | Binds lazily; invalid value fails notification dispatch. | Default | No |
| `Notifications:Worker:Enabled` | `Notifications__Worker__Enabled` | Conditional | `false` | Runs the notification retry worker. | Disabled: failed notification attempts are not retried. Invalid boolean stops the host. | `true` only if notification retries are wanted | No |
| `Notifications:Worker:PollIntervalSeconds` | `Notifications__Worker__PollIntervalSeconds` | Optional | `5` | Claim interval (1–300). | Out-of-range value stops the host. | Default | No |
| `Notifications:Worker:LeaseSeconds` | `Notifications__Worker__LeaseSeconds` | Optional | `300` | Attempt lease (30–3600, greater than the poll interval). | Out-of-range value stops the host. | Default | No |
| `Notifications:Worker:WorkerId` | `Notifications__Worker__WorkerId` | Optional | `<machine>-<guid>` | Worker identity recorded on a claimed attempt. | Generated when unset. | Default | No |
| `Ai:Insights:Provider` | `Ai__Insights__Provider` | Optional | `None` | Business insight provider. Only the deterministic `None` fallback is implemented. | Any other value stops the host at startup. | `None` | No |
| `Ai:Discovery:Provider` | `Ai__Discovery__Provider` | Optional | `None` | Product discovery provider. Only `None` (keyword fallback) is implemented. | Any other value stops the host at startup. | `None` | No |
| `Ai:MenuImport:Provider` | `Ai__MenuImport__Provider` | Conditional | `None` | Menu import extraction. `None` returns `MenuImports.ProviderNotConfigured`; `Fake` returns deterministic local rows; `MenuExtractionApi` calls the Menu Extraction API. | Any other value stops the host at startup. | `MenuExtractionApi` once the service is published; `Fake` for demos; otherwise `None` | No |
| `Ai:MenuImport:Api:BaseUrl` | `Ai__MenuImport__Api__BaseUrl` | Required when the provider is `MenuExtractionApi` | empty | Absolute `https` URL of the Menu Extraction API. | A missing or invalid value stops the host at startup. | The published service URL | No |
| `Ai:MenuImport:Api:TimeoutSeconds` | `Ai__MenuImport__Api__TimeoutSeconds` | No | `60` | Timeout of one extraction call. | A value outside 1 to 300 stops the host at startup. | `60` | No |

Print connectors and attendance devices authenticate with keys created through the API and stored in the database. They do not use host configuration.

## 8. Optional or feature-specific settings

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `OpenApi:ExposeOutsideDevelopment` | `OpenApi__ExposeOutsideDevelopment` | Optional | `false` | Exposes `/openapi/v1.json` and `/swagger` outside Development. | Missing/invalid behaves as `false`. | Keep `false` on MonsterASP unless deliberately exposing API docs | No |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0`, `...__1`, ... | Required for browser clients | `[]` in code; shipped config sets `https://cafehub-eight.vercel.app` | Exact allowed origins; wildcard rejected. Origins are normalized to lower-case scheme/host without default port or trailing slash. | With no origins, browser cross-origin calls fail CORS preflight. Invalid origin or non-HTTPS origin outside Development stops the host at startup. | `https://cafehub-eight.vercel.app` | No |
| `Cors:AllowedMethods` | `Cors__AllowedMethods__0`, ... | Optional | GET, POST, PUT, PATCH, DELETE, OPTIONS | Allowed methods. | Missing keeps defaults. | Default; keep `DELETE` | No |
| `Cors:AllowedHeaders` | `Cors__AllowedHeaders__0`, ... | Optional | Authorization, Content-Type, Idempotency-Key, X-Guest-Device, X-Correlation-Id | Allowed request headers. | Missing keeps defaults. | Default | No |
| `Cors:ExposedHeaders` | `Cors__ExposedHeaders__0`, ... | Optional | Location, Retry-After, X-Correlation-Id, Content-Disposition | Response headers readable by browsers. | Missing keeps defaults. | Default | No |
| `Cors:AllowCredentials` | `Cors__AllowCredentials` | Optional | `false` | Sends credentials in CORS. | `true` requires at least one allowed origin or startup fails. | `false` (bearer tokens do not need cookies) | No |
| `Cors:MaxAgeSeconds` | `Cors__MaxAgeSeconds` | Optional | `600` | Preflight cache lifetime (0–86400). | Out-of-range value stops the host. | Default | No |
| `RequestLimits:MaxBodyBytes` | `RequestLimits__MaxBodyBytes` | Optional | `1048576` | Maximum request body (1024–33554432). | Out-of-range value stops the host. | Default; raise only if uploads require it | No |
| `RequestLimits:MaxHeadersTotalBytes` | `RequestLimits__MaxHeadersTotalBytes` | Optional | `32768` | Maximum total header size (4096–131072). | Out-of-range value stops the host. | Default | No |
| `RateLimiting:AdminAuth:PermitLimit` | `RateLimiting__AdminAuth__PermitLimit` | Optional | `10` | Admin auth requests per window (1–1000). | Out-of-range value stops the host. | Default | No |
| `RateLimiting:AdminAuth:WindowSeconds` | `RateLimiting__AdminAuth__WindowSeconds` | Optional | `60` | Admin auth window (1–3600). | Out-of-range value stops the host. | Default | No |
| `RateLimiting:Global:PermitLimit` | `RateLimiting__Global__PermitLimit` | Optional | `300` | Global requests per window (1–100000). | Out-of-range value stops the host. | Default; raise if the frontend polls heavily | No |
| `RateLimiting:Global:WindowSeconds` | `RateLimiting__Global__WindowSeconds` | Optional | `60` | Global window (1–3600). | Out-of-range value stops the host. | Default | No |
| `Transport:Hsts:MaxAgeDays` | `Transport__Hsts__MaxAgeDays` | Optional | `365` | HSTS max age (1–730); applied outside Development. | Out-of-range value stops the host. | Default | No |
| `Transport:Hsts:IncludeSubDomains` | `Transport__Hsts__IncludeSubDomains` | Optional | `false` | HSTS includeSubDomains. | Missing keeps default. | Default unless the domain is fully HTTPS | No |
| `Transport:Hsts:Preload` | `Transport__Hsts__Preload` | Optional | `false` | HSTS preload directive. | Missing keeps default. | Keep `false` | No |
| `Transport:HttpsPort` | `Transport__HttpsPort` | Optional | `null` | Port used by HTTPS redirection. | Out-of-range value stops the host. | Leave unset behind the MonsterASP proxy unless redirects point to the wrong port. **Verify — MonsterASP** | No |
| `Transport:ForwardedHeaders:Enabled` | `Transport__ForwardedHeaders__Enabled` | Conditional | `false` | Trusts `X-Forwarded-For`/`X-Forwarded-Proto` from known proxies. | Enabled with no proxy/network entries stops the host at startup. Disabled behind a TLS-terminating proxy can make HTTPS redirection loop or log the wrong client IP. | **Verify — MonsterASP.** If their proxy terminates TLS, enable and list its addresses; otherwise leave disabled. | No |
| `Transport:ForwardedHeaders:KnownProxies` | `Transport__ForwardedHeaders__KnownProxies__0`, ... | Conditional | `[]` | Trusted proxy IPs. | Invalid IP stops the host. | **Needs Manual Value — MonsterASP support/control panel** | No |
| `Transport:ForwardedHeaders:KnownNetworks` | `Transport__ForwardedHeaders__KnownNetworks__0`, ... | Conditional | `[]` | Trusted proxy CIDR ranges. | Invalid CIDR stops the host. | **Needs Manual Value — MonsterASP support/control panel** | No |
| `Transport:ForwardedHeaders:ForwardLimit` | `Transport__ForwardedHeaders__ForwardLimit` | Optional | `1` | Number of proxies to unwrap (1–5). | Out-of-range value stops the host. | `1` unless MonsterASP adds another hop | No |
| `Orders:ResponseWindowSeconds` | `Orders__ResponseWindowSeconds` | Optional | `300` | Seconds a guest order waits for staff decision (30–3600). | Out-of-range value stops the host at startup. | Default | No |
| `Pagination:DefaultPageSize` | `Pagination__DefaultPageSize` | Optional | `20` | Default page size. | Invalid relation stops the host. | Default | No |
| `Pagination:MaxPageSize` | `Pagination__MaxPageSize` | Optional | `100` | Maximum page size. | Must be at least the default; invalid stops the host. | Default | No |
| `Subscription:GraceDays` | `Subscription__GraceDays` | Optional | `3` | Grace days after a period ends before suspension. | Negative value stops the host. | Default (proposal pending owner confirmation) | No |
| `Subscription:SuspendedRetentionDays` | `Subscription__SuspendedRetentionDays` | Optional | `90` | Days a suspended subscription is retained. | Negative value stops the host. | Default (proposal pending owner confirmation) | No |
| `Subscription:RenewalRequestLifetimeDays` | `Subscription__RenewalRequestLifetimeDays` | Optional | `7` | Days a renewal request stays pending. | Below 1 stops the host. | Default (proposal pending owner confirmation) | No |
| `Logging:LogLevel:Default` | `Logging__LogLevel__Default` | Optional | `Information` | Default log level. | Missing keeps default. | `Information` | No |
| `Logging:LogLevel:Microsoft.AspNetCore` | `Logging__LogLevel__Microsoft.AspNetCore` | Optional | `Warning` | ASP.NET Core log level. | Missing keeps default. | `Warning` | No |
| `AllowedHosts` | `AllowedHosts` | Optional | `*` | Host header filtering by the framework. | `*` accepts any host. | `*`, or the deployed host name for stricter filtering | No |

## 9. Development/seeding-only settings

| Configuration Key | Environment Variable | Required? | Default | Purpose | Failure Impact | MonsterASP Value | Secret? |
|---|---|---|---|---|---|---|---|
| `Seed:Enabled` | `Seed__Enabled` | Conditional | `false` | Enables both seed endpoints and the run. When false the endpoints return 404. | If true with an invalid seed configuration, startup fails. | `true` only while seeding; set `false` afterwards | No |
| `Seed:AllowInProduction` | `Seed__AllowInProduction` | Conditional | `false` | Explicitly allows the seed while the environment is `Production`. Does not enable seeding by itself. | Production run is refused with `Seed.ProductionNotAllowed` while false. | `true` only for this pre-launch MonsterASP environment, then back to `false` | No |
| `Seed:AllowedDatabaseHosts` | `Seed__AllowedDatabaseHosts__0`, ... | Conditional | `localhost`, `127.0.0.1`, `postgres`, `host.docker.internal` | Allow-list of Master database hosts the seed may target. | The seed is refused with `Seed.DatabaseHostNotAllowed` if the Master host is not listed. Must contain at least one host when seeding is enabled. | The VPS Master host. **Needs Manual Value — VPS** | No |
| `Seed:DemoPassword` | `Seed__DemoPassword` | Conditional (required when seeding is enabled) | None | Password assigned to every seeded demo account. Must satisfy the password policy. | Startup fails when `Seed:Enabled=true` and the password is missing or weak. Returned only in the run response; never logged. | A strong demo password. **Needs Manual Value — secret store** | Yes |
| `Seed:Profile` | `Seed__Profile` | Optional | `Small` | Seed volume. Only `Small` is accepted. | Any other value stops the host at startup. | `Small` | No |
| `Seed:ProvisioningTimeoutSeconds` | `Seed__ProvisioningTimeoutSeconds` | Optional | `60` | Seconds the seed waits per demo cafe for provisioning (1–600). | Out-of-range value stops the host at startup. | Default, or higher on a slow shared host | No |

The seed never runs automatically at startup. It runs only through `POST /api/v1/admin/dev/seed` under the `SuperAdmin` policy.

## 10. Settings that must NOT be configured on MonsterASP

| Configuration Key | Environment Variable | Reason |
|---|---|---|
| `Media:RootPath` | `Media__RootPath` | Overwritten by `Program.cs` at startup with `<ContentRoot>/../private/media`; a host value has no effect and hides the real path. Verify the computed path and permissions instead. |
| `ConnectionStrings:TenantDesignTime` | `ConnectionStrings__TenantDesignTime` | Design-time tooling only; the running app never reads it. |
| `TenantConnections:<secretReference>` | `TenantConnections__<secretReference>` | Legacy resolver is not registered; runtime tenant connections come from the registry plus `Provisioning:CredentialMasterKey`. |
| `Seed:AllowInProduction` with any value other than an explicit temporary `true` | `Seed__AllowInProduction` | Leaving it true after seeding re-opens the Production override. Turn it off with `Seed:Enabled`. |
| `Payments:Mock:AllowOutsideDevelopment` once a real provider is added | `Payments__Mock__AllowOutsideDevelopment` | The mock gateway must not be reachable in the final live environment. |
| `Ai:*:Provider` values other than the implemented ones | `Ai__Insights__Provider`, `Ai__Discovery__Provider`, `Ai__MenuImport__Provider` | Unsupported values stop the host. Use `None` (or `Fake` for demo menu import, or `MenuExtractionApi` with `Ai__MenuImport__Api__BaseUrl`). |
| `ASPNETCORE_ENVIRONMENT` = `Development` | `ASPNETCORE_ENVIRONMENT` | Disables HTTPS enforcement and changes OpenAPI/seed behaviour; the current deployment must stay `Production`. |

## Duplicate, obsolete, and conflicting entries

- **Duplicate defaults:** `appsettings.json` and `appsettings.template.json` both list the same keys and defaults. Only `appsettings.json` is loaded at runtime. The template is documentation and is not a second runtime source.
- **Obsolete:** `TenantConnections:*` / `TenantConnectionResolver` are retained only by a unit test; dependency injection uses `RegistryTenantConnectionResolver`.
- **Obsolete:** `ConnectionStrings:TenantDesignTime` is design-time only.
- **Overridden:** `Media:RootPath` is code-owned; any configured value is replaced before the media binder runs.
- **Conflict to watch:** `ASPNETCORE_ENVIRONMENT=Production` plus `Payments:Mock:AllowOutsideDevelopment=false` breaks payments; the current demo needs the flag true. That flag is also exactly what must be removed before the final launch.
- **Docs drift found:** `architecture/run-guide.md` previously said the seed always refuses `Production`; it now documents `Seed:AllowInProduction`. `appsettings.template.json` previously omitted the new flag; it is now present.
- **Missing from `appsettings.json`:** `ConnectionStrings`, `TenantDatabases`, `Media`, `Payments`, `Ai:MenuImport`, `Identity`, and all worker/retry sections. Their defaults live in code, so their absence from the file is expected, not a defect.

## MonsterASP deployment checklist

### Before publishing the new build

1. Confirm the deployment still uses `ASPNETCORE_ENVIRONMENT=Production`.
2. Obtain from the VPS:
   - `ConnectionStrings__Master` (full connection string, including `Host`)
   - `TenantDatabases__Host`, `TenantDatabases__Port`, `TenantDatabases__SslMode`, `TenantDatabases__MaxPoolSize`
   - `Provisioning__AdminConnectionString`
   - `Provisioning__SchemaInitializer__AdminConnectionString`
   - `Provisioning__CredentialMasterKey` — reuse the existing key; do not regenerate it
3. Obtain from MonsterASP / confirm in the control panel:
   - the exact public HTTPS origin for `Public__AppBaseUrl`
   - whether environment variables are supported and where they are entered
   - whether the site is behind a proxy and which proxy IPs/CIDRs to trust for `Transport__ForwardedHeaders__*`
   - the runtime version (.NET 10) and whether the app runs in-process or out-of-process
   - which directory is the content root after publish, and that its sibling `private/media` is writable (Local provider)
   - whether to use `Local` or S3, and if S3, the private bucket name, region, endpoint, and credentials (plus bucket CORS from `docs/media-storage.md`)
4. Set the remaining required values:
   - `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`, `Jwt__Tenant__Audience`
   - `Media__Local__SigningKey` while `Media__Provider=Local` (secret, at least 32 characters)
   - `PlatformSeed__SuperAdminEmail`, `PlatformSeed__SuperAdminPassword` (only if the Master database is fresh)
   - `Cors__AllowedOrigins__0=https://cafehub-eight.vercel.app` (the deployed frontend origin)
   - `Payments__Mock__AllowOutsideDevelopment=true` for this demo environment
5. For the demo seed:
   - `Seed__Enabled=true`
   - `Seed__AllowInProduction=true`
   - `Seed__DemoPassword=<strong demo password>`
   - `Seed__Profile=Small`
   - `Seed__AllowedDatabaseHosts__0=<Master host>`
   - `Provisioning__Worker__Enabled=true`
   - `Ai__MenuImport__Provider=Fake`
6. Leave everything else at code defaults unless the team has a reason to change it.

### After the seed run

1. Set `Seed__Enabled=false`.
2. Set `Seed__AllowInProduction=false`.
3. Optionally return `Ai__MenuImport__Provider` to `None`.
4. Keep the seeded rows; disabling the endpoints does not delete data.

### Local development vs MonsterASP

| Setting | Local Development | MonsterASP demo |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` (launch profile) | `Production` |
| `Public__AppBaseUrl` | `http://localhost:5088` | Public HTTPS origin |
| `TenantDatabases__SslMode` | `Prefer` | `Require` or stronger |
| `Seed__AllowInProduction` | Not set / `false` | `true` only while seeding |
| `Payments__Mock__AllowOutsideDevelopment` | Not required (Development is exempt) | `true` |
| Transport/forwarded headers | Disabled | Verify against the MonsterASP proxy |
| Secrets source | User Secrets | Host configuration / secret store |

### Capabilities that can safely use defaults

JWT lifetimes and clock skew, refresh-token lifetime, identity lockout, token/request rate limits, CORS methods/headers, request-size limits, HSTS values, order response window, pagination, subscription timings, notification retry values, provisioning retry values, worker poll/lease values, and all seed settings except `Enabled`, `AllowInProduction`, `AllowedDatabaseHosts`, and `DemoPassword`.

### Shared-hosting limitations

The repository does not document MonsterASP limits. The following are consequences of the code and must be checked against the plan:

- The app needs a writable directory outside the content root (`private/media`) for uploads, plus disk space for uploaded proofs, evidence, banners, and import files.
- Three optional background workers can run inside the same web process. Shared hosting may recycle or idle the process, delaying provisioning, upgrades, and notification retries. The seed requires the provisioning worker to run while the seed request is waiting.
- The ready health check (`/health/ready`) calls the Master database on every probe; use it only if the plan expects it.
- The ready health check needs outbound PostgreSQL access from the shared host to the VPS. Confirm the VPS firewall allows the MonsterASP outbound IPs.
- `Transport:ForwardedHeaders` and HTTPS redirection must match the host proxy. Wrong values can cause redirect loops.
- Environment-variable support and the exact entry point are unverified from the repository.

### Unknown / needs manual verification

- Whether MonsterASP supports `Seed__*`-style environment variables and which panel setting stores them.
- The public origin for QR links.
- Proxy IPs/CIDRs for forwarded headers.
- Writable media path and available disk quota.
- .NET 10 runtime availability on the plan.
- Whether the process is recycled on idle (affects workers).
- The existing deployment's current `Provisioning__CredentialMasterKey`; it must be preserved exactly.

## Verification of this document

- Keys and defaults were read from the binders and options classes under `src/CafeHub.Application`, `src/CafeHub.Infrastructure`, and `src/CafeHub.WebApi`.
- Startup ordering was read from `src/CafeHub.WebApi/Program.cs`, `src/CafeHub.WebApi/DependencyInjection.cs`, and `src/CafeHub.Infrastructure/DependencyInjection.cs`.
- Host-specific values are marked `Needs Manual Value` rather than guessed.
- No secret value appears in this document.
