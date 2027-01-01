# Load test baseline (k6)

Measure before optimizing. These scripts produce the performance baseline for
the four hot paths. They run **only** against a local or staging environment
with seeded data. A guard in `lib.js` refuses any `BASE_URL` whose host is
not `localhost`, `127.0.0.1`, `::1`, `*.local`, or a host containing
`staging`. Never point these scripts at production.

## Scenarios

| Script | Endpoint | Auth |
| --- | --- | --- |
| `guest-menu.js` | `GET /t/{slug}/api/v1/guest/qr/{code}/menu` | none |
| `order-submit.js` | `POST /t/{slug}/api/v1/guest/orders` | none, unique `Idempotency-Key` and `X-Guest-Device` per iteration |
| `bill-close.js` | `POST /t/{slug}/api/v1/bills/{billId}/close` | `Bearer ACCESS_TOKEN`, one seeded bill per iteration |
| `dashboard.js` | `GET /t/{slug}/api/v1/dashboard` | `Bearer ACCESS_TOKEN` |

## Required seeded data

Seed a disposable tenant on the local/staging database first:

- A tenant with a known slug (`TENANT_SLUG`) and one table QR code
  (`QR_CODE`) that resolves to the guest menu.
- One available product with a size: `PRODUCT_ID`, `SIZE_ID`, and its current
  `EXPECTED_UNIT_PRICE` (and optionally `EXPECTED_TOTAL`). Order submit sends
  expected prices, so stale prices fail validation instead of measuring the
  happy path.
- A staff/owner access token for that tenant (`ACCESS_TOKEN`) with dashboard
  and bill-close permissions. Tokens expire; mint a fresh one per run and
  never commit it.
- For bill close: a pool of **open** bills, one per planned iteration, passed
  as comma-separated GUIDs in `BILL_IDS`. Closing is one-shot, so each
  iteration consumes exactly one bill and the scenario stops when the pool is
  exhausted. Re-seed before every run.

## Configuration (environment variables only)

No secrets live in these scripts. Everything comes from the environment:

| Variable | Used by | Notes |
| --- | --- | --- |
| `BASE_URL` | all | default `http://localhost:5000`; guard applies |
| `TENANT_SLUG` | all | seeded tenant slug |
| `QR_CODE` | guest-menu, order-submit | seeded table QR code |
| `PRODUCT_ID`, `SIZE_ID`, `EXPECTED_UNIT_PRICE` | order-submit | seeded product/size and current price |
| `EXPECTED_TOTAL`, `QUANTITY`, `SERVICE_TYPE`, `GUEST_DISPLAY_NAME` | order-submit | optional |
| `ACCESS_TOKEN` | bill-close, dashboard | fresh bearer token |
| `BILL_IDS` | bill-close | comma-separated open bill GUIDs |
| `CLOSE_REASON` | bill-close | optional, default `Load test bill close` |
| `FROM`, `TO`, `BRANCH_ID` | dashboard | optional query filters (`yyyy-MM-dd`) |
| `PEAK_VUS`, `RAMP_UP`, `STEADY`, `RAMP_DOWN`, `THINK_TIME_S` | ramping scenarios | conservative defaults: 10 VUs, 30s/1m/15s, 1s think time |
| `P95_MS` | all | overrides the per-scenario p95 threshold |

## Running

```bash
k6 run -e BASE_URL=http://localhost:5000 -e TENANT_SLUG=demo \
  -e QR_CODE=<seeded-code> tests/load/guest-menu.js

k6 run -e BASE_URL=http://localhost:5000 -e TENANT_SLUG=demo \
  -e QR_CODE=<seeded-code> -e PRODUCT_ID=<guid> -e SIZE_ID=<guid> \
  -e EXPECTED_UNIT_PRICE=50 tests/load/order-submit.js

k6 run -e BASE_URL=http://localhost:5000 -e TENANT_SLUG=demo \
  -e ACCESS_TOKEN=<token> -e BILL_IDS=<guid>,<guid> tests/load/bill-close.js

k6 run -e BASE_URL=http://localhost:5000 -e TENANT_SLUG=demo \
  -e ACCESS_TOKEN=<token> tests/load/dashboard.js
```

Validate a script without sending traffic:

```bash
k6 inspect tests/load/guest-menu.js
```

## Rate limiting

The API rate-limits auth and guest paths and answers `429`. The scripts count
those separately in the `rate_limited_429` counter instead of folding them
into the error rate, and the default ramp is deliberately conservative
(10 VUs, 1s think time). If `rate_limited_429` climbs, the run is measuring
the limiter, not the endpoint: lower `PEAK_VUS`, raise `THINK_TIME_S`, or use
the staging rate-limit settings intended for load testing, and record which
you did in the report. `server_errors_5xx` must stay at zero; the
`success_rate` threshold (> 99% expected statuses) fails the run otherwise.

## Reading the results

From the k6 summary, record per scenario:

- `http_req_duration`: report **p50** (`med`) and **p95** (`p(95)`).
- **Error rate**: `success_rate` (expected statuses) plus the raw
  `http_req_failed` figure, with `rate_limited_429` reported separately.
- Throughput (`http_reqs` rate), VUs reached, and test duration.
- Whether thresholds passed (`P95_MS` defaults: guest menu 500ms, order
  submit 800ms, bill close 800ms, dashboard 1000ms).

Export raw data when comparing runs: `k6 run --out json=results.json ...`
(keep result files out of git).

## Slow SQL

Enable `pg_stat_statements` on the local/staging PostgreSQL (add it to
`shared_preload_libraries`, restart, `CREATE EXTENSION pg_stat_statements;`),
reset it before the run, then inspect the slowest statements afterwards:

```sql
SELECT pg_stat_statements_reset();
-- run the scenario, then:
SELECT calls,
       round(mean_exec_time::numeric, 2) AS mean_ms,
       round(total_exec_time::numeric, 2) AS total_ms,
       rows,
       left(query, 200) AS query
FROM pg_stat_statements
ORDER BY total_exec_time DESC
LIMIT 20;
```

Record the top statements by total and mean time next to the k6 numbers.
Tenant databases are separate per cafe, so run this against the seeded
tenant database (and the master database if tenant resolution looks slow).

## Hardware and environment record

Every baseline report must state what produced the numbers:

- Machine: CPU model/cores, RAM, disk type; whether k6, the API, and
  PostgreSQL shared one host or were separate.
- Versions: .NET runtime, PostgreSQL, k6; build configuration (Release).
- Data volume: tenant count, branches, products, orders/bills seeded.
- Rate-limit settings in effect and any `429` counts.
- Date, commit SHA, and the exact env values used (except secrets).

## Proposed targets for TBD-17 (not approved)

Performance targets are still open in the PRD as TBD-17. The thresholds in
these scripts are a **proposal** to start that discussion, not an approved
requirement:

| Scenario | Proposed p95 | Proposed error rate |
| --- | --- | --- |
| Guest menu | < 500ms | < 1% excluding 429 |
| Order submit | < 800ms | < 1% excluding 429 |
| Bill close | < 800ms | < 1% excluding 429 |
| Dashboard | < 1000ms | < 1% excluding 429 |

Replace them once TBD-17 is decided and a first baseline on representative
hardware exists.

## Capacity profiles (mixed traffic)

`capacity-mixed.js` drives realistic mixed traffic in one scenario
(~70% guest menu, ~20% order submit, ~5% bill close, ~5% dashboard) and
selects the load shape with `PROFILE`:

| Profile | Shape | Question it answers |
| --- | --- | --- |
| `ramp` | steps 10/50/100/200/350/500 VUs, 15s climb + 45s hold each | at which step does latency bend (the knee)? |
| `stress` | steps 100/200/350/500/700/900 VUs | where does it break, and what fails first? |
| `spike` | 20 VUs, jump to 300 in 10s, hold 1m | sudden peak-hour burst |

Override with `STEPS=10,100,300`, `STEP_CLIMB`, `STEP_HOLD`,
`BASE_VUS`/`SPIKE_VUS`/`SPIKE_RAMP`/`SPIKE_HOLD`, or a full
`STAGES=30s:50,1m:50,15s:0` list. `THINK_TIME_S` defaults to 1s, so
requests/sec is roughly VUs / (think time + response time); state the think
time whenever translating VUs into concurrent users.

Bill close consumes one seeded open bill per hit from `BILL_IDS`; when the
pool is exhausted those iterations fall back to guest menu, so seed at least
as many open bills as planned iterations (one open bill per table) or accept
that the bill-close share shrinks late in the run and say so in the report.

Raise the local rate limit for capacity runs (for example
`RateLimiting__Global__PermitLimit`) so `429` responses do not mask the real
ceiling, and record the setting. Also record `TenantDatabases:MaxPoolSize`:
the per-tenant connection pool is a first-class capacity knob, and a small
pool shows up as latency cliffs and pool-exhaustion 500s long before CPU or
SQL saturate.

### Reading the knee

Export points (`--out json=points.json.gz`) and bucket `http_req_duration`
by time. The knee is the first step where p95 leaves the flat band of the
previous steps or errors appear; throughput (requests/sec) usually flattens
at the same step. Report per step: VUs, requests/sec, p50/p95/p99, error
rate, `429` count, and API/database CPU and memory. Local single-host numbers
are a conservative floor, not a production capacity claim.

## Realistic one-year seed

`seed-realistic.sql` grows a demo tenant to one year of an active cafe,
generated inside the database. Run it against a local or staging tenant
database only, after the normal demo seed created branches, tables,
products, and sizes:

```bash
psql "$TENANT_DB_URL" -v orders=65700 -v open_bills=2000 \
  -f tests/load/seed-realistic.sql
```

Defaults model ~180 orders/day for 365 days across the existing branches:
65,700 orders, ~131k order items, and one closed bill, payment, and receipt
per accepted order (~55.8k each), plus 2,000 open bills for bill-close runs.
Open bills carry no `table_id` because `uq_bills_table_open` allows one open
bill per table, which would cap the pool at the table count. The script is
re-runnable: previous `loadseed` rows are deleted first, and
`order_number_counters` is re-synced to the seeded history so live orders do
not collide with seeded order numbers. No real customer data, no secrets.

Use it before capacity runs so dashboard/report queries scan realistic
history instead of the small demo seed, and measure the dashboard explicitly
at 7, 30, and 365-day ranges: on year-scale data its aggregate queries, not
the guest paths, set the latency floor. Record the seeded volumes, database
size, `TenantDatabases:MaxPoolSize`, and the slowest statements from
`pg_stat_statements` (reset it in the tenant database before the run) with
every result.
