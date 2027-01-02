# Route and Versioning Conventions

> **Status: Confirmed.** The owner approved the route and versioning design for
> `Feature/SA_ApiVersioning` on 2027-01-02. This document records the agreed HTTP contract; no
> existing URL or response body changed.

## Purpose

This document records the single route and versioning shape for the CafeHub HTTP surface. The
PRD requires a defined versioning strategy and tenant and branch resolution behavior before
production sign-off (PRD section 10.4 "API Behavior") and explicitly does not lock the final
endpoint route naming. Every rule below is the agreed convention for this repository.

## Route templates

- Platform endpoints (tenant-independent): `/api/v1/{resource}`
- Tenant-scoped endpoints (one cafe business): `/t/{slug}/api/v1/{resource}`

The version segment `v1` is a path segment in both families. Platform routes carry it directly
after `/api`; tenant-scoped routes carry the tenant prefix first, then the version, e.g.
`/t/{slug}/api/v1/{resource}`. Controllers declare these explicit route templates; there is no
versioning package, header negotiation, or query-string negotiation.

## Version segment rules

- The version is exactly one path segment in the form `v{major}` (`v1` today).
- A new major version is created only for breaking contract changes: removed or renamed members,
  changed request or response shapes, changed status-code mapping, changed authentication
  requirements. The old version stays available side by side (`/api/v1/...` next to
  `/api/v2/...`) during a transition window decided later.
- Non-breaking additions (new optional members, new endpoints) stay inside `v1`.
- Unknown versions are not mapped and return `404`; there is no fallback to `v1` or to the
  latest version.
- Every controller action belongs to a versioned family. The guard test
  `tests/CafeHub.UnitTests/RouteVersioningCoverageTests.cs` inspects each controller action's
  effective route template (including action-level and absolute templates) and allows only the
  supported versions listed there.
- When a new major version is added, update the guard test's supported versions and every
  hardcoded path allowlist or transformer that matches versioned paths, including upload body
  limits, OpenAPI operation samplers/filters, idempotency and required-query header metadata,
  and security/tenant path handling. Existing `v1` routes and responses must stay unchanged.

## Unversioned operational endpoints

The following routes are deliberately outside the versioned API controller families:

| Category | Routes | Rule |
|---|---|---|
| SignalR hubs | `/t/{slug}/hubs/orders`, `/t/{slug}/hubs/insights` | Unversioned and tenant-scoped through `/t/{slug}`. A breaking hub contract change uses a new hub path while the old path remains until retirement. |
| Health checks | `/health/live`, `/health/ready` | Unversioned operational probes; excluded from OpenAPI and rate limiting. |
| API documentation | `/`, `/swagger`, `/swagger/*`, `/openapi/v1.json`, `/openapi/ai.json` | Documentation/tooling routes, mapped only when `OpenApiExposurePolicy` exposes documentation. The `v1` in `/openapi/v1.json` is the built-in default OpenAPI document name, not API version negotiation. |

No other controller action or HTTP API route may be added outside the `/api/v1/...` or
`/t/{slug}/api/v1/...` families; the route versioning guard test enforces this.

## `{slug}` handling

- `/t/{slug}` marks a request as tenant-scoped; `{slug}` is a placeholder for the per-tenant
  slug resolved against the tenant registry at request time by `TenantResolutionMiddleware` and
  `TenantRouteSlugParser`.
- An unknown, inactive, malformed, or unmatched slug fails closed with the uniform
  `404 Tenant.Unavailable` response; a tenant bearer token presented on a route for a different
  tenant is treated the same way. A caller-supplied slug alone is never proof of authorization.
- Tenant identification stays in the path prefix. Header-based and subdomain tenant
  identification were not chosen for the MVP by owner decision of 2026-10-19.

## Reserved prefix rule

- `/t/` is reserved for the tenant prefix only. Platform routes must never begin with `/t/`.
- Rejected alternative: allowing platform resources under `/t/` — collides structurally with
  tenant routes and hides which surface a request targets.

## Resource naming rules

- Collection resources are plural, lowercase, kebab-case nouns: `orders`, `provisioning-requests`.
- No verbs in collection paths; actions that are not CRUD-able as resources are sub-resources
  (for example `/orders/{id}/events`).
- Rejected alternative: singular camelCase resources (`/api/v1/orderList`) — inconsistent with
  kebab-case URL readability and upgrades wording asymmetry.

## OpenAPI grouping

- The built-in OpenAPI document is mapped at `/openapi/{documentName}.json`. The default
  document is `/openapi/v1.json`; the named AI document is `/openapi/ai.json`. Both follow
  `OpenApiExposurePolicy` (Development or `OpenApi:ExposeOutsideDevelopment=true`).
- Swagger UI is mapped at `/swagger` and points at `/openapi/v1.json`; `/` redirects to
  `/swagger`. These are tooling routes, not versioned API routes.
- Platform and tenant-scoped controller routes share the default document; the AI document
  filters to the AI paths and reports document version `v1` in its info metadata.
- Tenant paths are templated with `{slug}` as a documented parameter; no tenant value is baked
  into the document.
- Rejected alternative: splitting platform and tenant-scoped controller routes into two
  OpenAPI documents — two URLs to publish and align when one contract document is enough.

## Adding a future major version

1. Add new controller actions with explicit route templates under `/api/v2/...` or
   `/t/{slug}/api/v2/...`; reuse Application handlers and keep existing `v1` controllers and
   responses untouched.
2. Keep `v1` live alongside `v2` through the agreed transition window, then retire `v1` only by
   a separate owner decision.
3. Update the route versioning guard's supported versions and every version-sensitive path
   allowlist/OpenAPI transformer listed under "Version segment rules".

## Rejected alternatives

| Alternative | Status | Reason |
|---|---|---|
| Header-based API version (`X-Version: 2`) | Rejected | Versions leave the URL; deep links, caches, and shared snippets lose the version they pin. |
| Query-string API version (`?api-version=2`) | Rejected | Same discovery problem: URLs of differing versions collide on the same path and cache keys fragment. |
| Unversioned routes defaulting to the latest version | Rejected | Invisible version drift; unknown versions would silently succeed. |
| Subdomain tenant identification (`{slug}.api.example.com`) | Not chosen for the MVP by owner decision of 2026-10-19 | TLS/wildcard/certificate concerns ruled it out. |
| Header-based tenant identification (`X-Tenant-Slug`) | Not chosen for the MVP by owner decision of 2026-10-19 | The MVP owns the path prefix; headers keep tenants invisible in URLs and logs. |
