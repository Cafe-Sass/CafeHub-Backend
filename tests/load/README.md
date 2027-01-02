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
| `capacity-mixed.js` | mixed 70/20/5/5 across the four paths, one tenant | token + login refresh |
| `multi-tenant.js` | same mix across hot + quiet tenant groups | one login per tenant in `setup()` |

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
| `max` | steps 400/600/800/1000/1200 VUs, 15s climb + 45s hold each | highest load before sustained errors or throughput collapse |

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

## Soak profile

`PROFILE=soak` holds a steady moderate load for a long window to surface
memory leaks and gradual degradation: `SOAK_RAMP` (default `2m`) up to
`SOAK_VUS` (default 45), `SOAK_HOLD` (default `60m`) steady, then 1m down.
Pick `SOAK_VUS` below the measured knee. For long runs pass the bill pool
with `BILL_IDS_FILE` (a path to a comma/newline list) instead of `BILL_IDS`,
because thousands of GUIDs exceed OS argument limits, and set
`EXPECTED_VUS` to the peak VU count so each VU walks its own pool slice.
Access tokens live at most 60 minutes; provide `LOGIN_EMAIL` and
`LOGIN_PASSWORD` so the script refreshes on `401` the way a real client
would, and record that auth rate limits can throttle a mass refresh.

## Capacity report (local measurement series)

All numbers below are from one local host (4 vCPU, 7.8 GiB RAM) running the
API, PostgreSQL, and k6 together on loopback, think time 1s unless stated.
They are a conservative floor for comparison, not a production claim.
Production adds network latency, shared-hosting limits, and real tenant mix.

| Stage | Load | Result | First saturated resource |
| --- | --- | --- | --- |
| Baseline (small seed) | 10 VUs per scenario | p95 18-59ms, 0% errors | none |
| Ramp/stress (small seed) | mixed, steps to 500 VUs | knee 100-200 VUs (~100 req/s healthy), collapse at 200 | per-tenant connection pool (size 10) |
| After connection-hold fix | mixed 200-300 VUs | 105-160 req/s, 0% errors at pool 10 and 30 | measurement host queueing |
| Realistic one-year seed | mixed steps to 400 VUs | ceiling ~65 req/s, knee 50-100 VUs, 0% errors to 400 | dashboard aggregates + order-number counter row |
| Spike (one-year seed) | 20 to 300 VUs in 10s | p95 3.2s during jump, 0% errors | dashboard aggregates |
| Soak (one-year seed) | 45 VUs, 60m hold | 140,762 iterations, 37.2 req/s avg, p95 499ms overall, 99.53% checks passed | see below |
| Max / collapse (one-year seed) | mixed steps 400-2400 VUs | 0% errors to 1200 VUs, 0.36% at 1600, 7.84% at 2000 (dashboard client timeouts) | order-number counter row + dashboard aggregates queueing on the tenant pool |

Soak detail (45 VUs mixed, dashboard range 30 days, pool 30): throughput
held 34-43 req/s per 5-minute bucket with no downward trend; API RSS stayed
in a 203-287 MB band (avg 227 MB, no growth trend, so no leak signal);
API CPU averaged ~20% of one core after warm-up. Latency p95 per bucket
rose from ~250ms early to ~1.0-1.5s mid-run and recovered to ~400ms late,
tracking host memory pressure (available RAM fell to ~200-400 MB) rather
than a monotonic degradation. 317 responses were `500` (0.22%): the local
PostgreSQL `max_connections=50` was below the summed pool sizes
(master 30 + tenant 30), so connection slots ran out under bursts. Size
pools so their sum stays below the database limit. A further 358 `401`s at
the end were the 60-minute token expiry; refresh logins were throttled by
the auth rate limit (331 `429`s), which is a client-refresh artifact to
plan around, not a capacity ceiling.

Per-scenario soak p95: guest menu 118ms, order submit 505ms, bill close
239ms, dashboard (30-day range) 7,990ms. Against the proposed TBD-17
targets (menu 500ms, order 800ms, bill 800ms, dashboard 1000ms, errors
<1%): menu, order, and bill meet them at this load; dashboard does not on
year-scale data, and total error rate (0.46% failed checks) stays under 1%.
TBD-17 remains unapproved; these are measurements against a proposal.

Translating to concurrent users: at 1s think time, 45 VUs is ~37 req/s
sustained for an hour on one tenant with year-scale data. With a realistic
10s think time the same request rate is roughly 370 concurrent browsing
users per tenant, and the measured ~65 req/s ceiling is roughly 650. These
are single-tenant numbers; multi-tenant capacity shares API CPU, the master
database, and the PostgreSQL connection budget across tenants and needs its
own measurement.

Production sizing guidance from this floor: start with at least 2-4 vCPU
and 4-8 GiB RAM for the API separate from the database host, keep
`TenantDatabases:MaxPoolSize` near 30, and budget total connections as
tenants x pool size plus master pool against PostgreSQL `max_connections`
with headroom (or put PgBouncer in front before tenant count grows). The
next code-level wins, in order, are aggregating the dashboard queries and
reducing order-number counter contention; both move the ceiling more than
larger hardware at this scale.

### Max / collapse run (one-year seed)

`PROFILE=max` steps past the known ceiling until sustained errors appear
(stop criterion: errors above ~1% for a full hold, or throughput falling
while VUs rise). Two runs on the same host and seed, pool 30, think time
1s, dashboard range 30 days, local PostgreSQL `max_connections=200` so the
connection budget (master 30 + tenant 30) did not contaminate the result.
Per-step figures are bucketed by completion time inside each 45s hold, so
they lag the VU step that produced them; read them as bands, not instants.

| Step | req/s | p50 | p95 | p99 | Errors |
| --- | --- | --- | --- | --- | --- |
| 400 VUs | 55.9 | 5.29s | 18.93s | 22.93s | 0% |
| 600 VUs | 67.9 | 7.88s | 22.28s | 26.81s | 0% |
| 800 VUs | 72.8 | 9.59s | 12.83s | 35.50s | 0% |
| 1000 VUs | 64.5 | 13.81s | 37.63s | 45.82s | 0% |
| 1200 VUs | 79.2 | 15.08s | 16.91s | 50.10s | 0% |
| 1600 VUs | 61.9 | 19.18s | 28.50s | 28.90s | 0.36% |
| 2000 VUs | 83.9 | 24.91s | 60.00s | 60.01s | 7.84% |
| 2400 VUs | 93.6 | 28.62s | 60.00s | 60.00s | 5.15% |

Collapse point: between 1600 and 2000 VUs on this host. Every error was a
dashboard request hitting the 60s client timeout (880 timeouts in the
1600-2400 run, dashboard success 6%); guest menu, order submit, and bill
close stayed at 100%, and there were no 500, 401, or 429 responses.
Throughput did not collapse (it kept rising to ~94 req/s in completion
buckets); latency queueing is what breaks first, which is graceful
degradation, not a crash. At a realistic 10s think time the same request
rates are roughly 620-940 concurrent browsing users on one tenant, but at
multi-second latency long before that, so the usable ceiling remains the
~65 req/s knee from the realistic-seed stage, not the collapse point.

First saturated resource: the order-number counter row. In
`pg_stat_statements` for the 1600-2400 run its upsert averaged 1.42s over
3,586 calls and 5,110s total, an order of magnitude above every dashboard
aggregate (105-172ms mean each). Requests queue on that row and on the
30-connection tenant pool (DB connections pinned at ~57-60, pool-rent
waits in the API log), so dashboard requests, the heaviest per request,
time out first. Measurement-host caveat: k6 itself held ~4.2 GiB RSS at
2400 VUs and host available RAM dipped under 100 MB during VU
preallocation, so part of the queueing at the top steps is the shared
host, and these VUs are an upper-bound demonstration, not a sizing claim.

### Multi-tenant capacity (50 tenants)

`multi-tenant.js` runs the same 70/20/5/5 mix across many tenants at once:
hot tenants and quiet tenants are separate k6 scenarios in the same run, so
quiet-tenant p95 next to a hot neighbor is the noisy-neighbor check. Tenants
come from `TENANTS_FILE` (JSON: slug, group, QR code, product/size/price,
open-bill pool per tenant); `setup()` logs in once per tenant with
`LOGIN_EMAIL`/`LOGIN_PASSWORD`, which must work for every seeded tenant.
`HOT_VUS`/`QUIET_VUS` spread round-robin over their group; `DURATION` sets
the hold. The production guard from `lib.js` applies unchanged.

Local setup for these numbers: 50 tenants, each its own database cloned from
the demo seed. 5 hot tenants seeded with `seed-realistic.sql` at one year
(65,700 orders, 2,000 open bills each); 45 quiet tenants at 10,000 orders
and 300 open bills each; 3.3 GiB of tenant databases total. Pool 30 per
tenant, think time 1s, dashboard range 30 days, 90s holds, same shared
4 vCPU / 7.8 GiB host (API + PostgreSQL + k6). Auth rate limit raised
locally so 50 setup logins are not throttled.

Tenant-count scaling at fixed total load (95 VUs: 50 over 5 hot tenants,
45 over the quiet group):

| Tenants | req/s | Hot p50/p95 | Quiet p50/p95 | Errors |
| --- | --- | --- | --- | --- |
| 10 | 86.0 | 25ms / 375ms | 26ms / 205ms | 0% |
| 25 | 84.4 | 20ms / 395ms | 21ms / 186ms | 0% |
| 50 | 80.6 | 24ms / 314ms | 27ms / 217ms | 0% |

Going from 10 to 50 tenants at the same total load costs about 6% of
throughput; tenant count itself is not the bottleneck at this scale. Total
request rate is: the platform ceiling measured single-tenant (~65 req/s
usable, ~80-100 req/s pushed) is shared across all tenants, it does not
multiply per tenant. At 10s think time, ~80 req/s is roughly 800 concurrent
browsing users across the whole platform on this host, however they split
between cafes.

Noisy neighbor and shared bottlenecks (50 tenants):

| Run | Load | req/s | Hot p95 | Quiet p95 | Errors |
| --- | --- | --- | --- | --- | --- |
| Baseline | 5 hot + 45 quiet VUs | 45.7 | 151ms | 55ms | 0% |
| Hot neighbor, `max_connections=200` | 150 hot + 45 quiet VUs | 73.3 | 7.35s | 1.81s | 12.19% (all 5xx) |
| Same, `max_connections=1600` | 150 hot + 45 quiet VUs | 72.1 | 6.11s | 2.39s | 0% |
| Pushed | 250 hot + 225 quiet VUs | 100.0 | 28.9s | 3.92s | 0.86% (order-submit 5xx) |

First shared bottleneck: the PostgreSQL connection budget. With
`max_connections=200`, total connections pinned at 199 (151 tenant + 97
master at peak samples) and the database refused new connections
("remaining connection slots are reserved for superusers", 1,838 log
lines), turning 12% of requests into 500s across hot and quiet tenants
alike. The budget is tenants x pool (50 x 30 = 1,500 potential) plus the
master pool; it must stay under `max_connections` with headroom, or
PgBouncer must sit in front, before tenant count grows. Raising the local
limit to 1600 removed every error at the same load.

Second shared bottleneck: the master pool. Master connections pinned at
100 (the Npgsql default; the master connection string sets no pool size)
in both pushed runs, so per-request tenant-registry lookups queue on the
master pool while tenant connections were 208-384 of 1,500 potential.
Sizing the master pool explicitly, and caching the registry lookup, are
the multi-tenant follow-ups; tenant pools were never the limit here.

Noisy-neighbor verdict: isolation is partial. Quiet tenants keep working
with zero errors in every run once the connection budget is sized, but
their p95 rises from 55ms baseline to 2.39s beside a 150-VU hot group and
3.92s at 475 total VUs, because backend CPU, the master pool, and
PostgreSQL itself are shared. Per-tenant databases and pools protect
correctness and keep one cafe's order counter from blocking another's;
they do not protect latency. API memory stayed 341-542 MB across runs;
host load average spiked to 40 during the connection-refusal run (retry
storm) and 18 in the clean hot-neighbor run, so part of the top-end
queueing is the shared measurement host, as before.
