# Execution runbook (manual, VPS / hosted)

This is a **manual** procedure for an operator. Nothing in this repository was run against a
VPS, hosted database, or MonsterASP during this work. All verification was local and isolated.

The seed is additive: it never deletes, truncates, or drops data. Still, take a backup before
the first run because you cannot undo a seed run by running it again.

## 0. Preconditions

- [ ] The target API build includes this branch/commit.
- [ ] The operator has Super Admin credentials for the target environment.
- [ ] A recent backup of the Master database exists. (Tenant databases are created by
      provisioning; back them up if they already exist.)
- [ ] The provisioning worker is enabled and running.
- [ ] You know the real Master DB host; it must be in `Seed:AllowedDatabaseHosts`.
- [ ] You know the public app origin used to build QR links.

## 1. Apply the Master schema

Run before starting the API if the environment does not auto-migrate:

```bash
dotnet ef database update --context MasterDbContext \
  --project src/CafeHub.Infrastructure \
  --startup-project src/CafeHub.WebApi
```

(`Database:ApplyMasterMigrationsOnStartup` may do this automatically if enabled.)

## 2. Configure the environment

Set these environment variables on the API service (`__` is the configuration separator).
Do not commit secrets to the repository.

```text
ASPNETCORE_ENVIRONMENT=<Development | Staging | Production>
ConnectionStrings__Master=<existing master connection string>
Seed__Enabled=true
Seed__DemoPassword=<a strong demo password>
Seed__AllowedDatabaseHosts__0=<exact Host value from ConnectionStrings__Master>
Seed__ProvisioningTimeoutSeconds=120
Provisioning__Worker__Enabled=true
Ai__MenuImport__Provider=Fake
Public__AppBaseUrl=<public app origin, e.g. https://app.example.com>
```

If and only if the environment is named `Production` (for example the current MonsterASP
demo), also set:

```text
Seed__AllowInProduction=true
```

Never set `Seed__AllowInProduction=true` in a real production environment. Keep it `false` in
Development and Staging.

Notes:

- `Seed__AllowedDatabaseHosts__0` must match the **host** portion of the Master connection
  string exactly (for example `postgres`, `host.docker.internal`, or the managed DB hostname).
  The default list only allows local hosts.
- `Seed__Profile=Small` is optional; the default dataset is the two-cafe dataset described in
  `DATASET_DESIGN.md`.
- `Seed__ProvisioningTimeoutSeconds` defaults to 60. Use 120+ on a slower VPS.

## 3. Restart the API

Restart so the new configuration is loaded. Confirm the API is healthy before continuing.

## 4. Get a Super Admin token

```http
POST /api/v1/admin/auth/login
Content-Type: application/json

{ "email": "<super-admin-email>", "password": "<super-admin-password>" }
```

Save `accessToken`.

## 5. Run the seed once

```http
POST /api/v1/admin/dev/seed
Authorization: Bearer <super-admin-token>
```

Expected: HTTP 200. Save the entire response:

- `summary.cafes[]` — slugs, accounts, branch/table QR paths and URLs, WiFi QR link, voucher
  examples, one guest order reference and one guest bill reference per cafe.
- `demoPassword` — the configured demo password.
- `secrets[]` — creation-only print connector / attendance device keys. **Save these now**;
  later runs do not repeat them.

Record each `summary.steps[].status` (`Created` on a fresh dataset).

## 6. Verify

1. Confirm every step is `Created` on the first run.
2. Run the seed once more: every step must be `Exists`, and the response must not add data.
   (Locally, the second run produced a byte-identical full-database snapshot.)
3. Spot-check the admin screens:
   - Plans list shows `demo-basic` and `demo-pro`.
   - Onboarding list shows the two approved demo cafes, the pending example, and the rejected
     example.
   - Both demo tenants are active.
4. Sign in as a demo owner and open the dashboard/orders/bills screens.
5. Open a table QR URL from the summary and place a guest order.
6. Check `GET /t/{slug}/api/v1/attendance/history` for Nagma (QR) and Qamar (device).
7. Check `GET /t/{slug}/api/v1/branches/{branchId}/print-jobs` for Succeeded/Queued/Failed.

## 7. Disable the seed after the run

```text
Seed__Enabled=false
Seed__AllowInProduction=false
```

Restart the API. Both seed endpoints then return 404. **Disabling the seed does not delete the
seeded rows.**

## 8. Rollback / removal (only if required)

The seed cannot remove its own data. Two safe options:

1. **Restore the backup** taken in step 0. This is the simplest and most reliable rollback.
2. **Manual removal** (advanced, destructive, requires review):
   - Confirm the exact demo slugs and ids first: `demo-nagma`, `demo-qamar`.
   - Remove the two tenant databases and the matching platform rows in dependency order, or
     use the application's own tenant-offboarding flow if one exists.
   - Do not run ad-hoc `DELETE`/`DROP` against a shared database without a verified backup.

Never attempt to "undo" the seed by re-running it. The seed is additive by design.

## 9. Troubleshooting

| Symptom | Cause | Action |
|---|---|---|
| `Seed.Disabled` / 404 | `Seed__Enabled` is false | Set true and restart |
| `Seed.ProductionNotAllowed` | `Production` without opt-in | Set `Seed__AllowInProduction=true` only for a non-real pre-launch environment |
| `Seed.DatabaseHostNotAllowed` | Master host not allow-listed | Add the exact host to `Seed__AllowedDatabaseHosts__N` |
| `Seed.RequestStateConflict` | A demo onboarding request is in a state the seed cannot reach without deleting data | Inspect the named request; do not overwrite it. Resolve manually or use a fresh environment |
| `Seed.ProvisioningTimedOut` | Worker disabled/slow | Enable `Provisioning:Worker:Enabled`, raise `Seed:ProvisioningTimeoutSeconds`, rerun |
| `Seed.TenantSchemaBehind` | Tenant DB migrations behind | Upgrade the tenant schema, rerun |
| `Seed.OwnerSignInFailed` | Demo password mismatch | Ensure `Seed__DemoPassword` matches the accounts and rerun |
| 500 with `Seed.StepFailed` | A step failed | Read the `detail` field; the run is safe to repeat after fixing the cause |

## 10. What this runbook deliberately excludes

- No automated remote deploy step.
- No remote database access from this repository or from the verification session.
- No real customer data, credentials, or production secrets belong in this document.
