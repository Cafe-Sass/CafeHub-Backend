import http from 'k6/http';
import { check, sleep } from 'k6';
import exec from 'k6/execution';
import { baseUrl, env, record, uniqueId } from './lib.js';

// Multi-tenant capacity: the same 70/20/5/5 mix as capacity-mixed.js, but
// spread across many tenants, each with its own database and connection
// pool, to measure the shared bottlenecks (backend process, master DB,
// total PostgreSQL connections) and noisy-neighbor effects.
//
// Tenants come from TENANTS_FILE, a JSON array:
//   [{ "slug": "load-01", "group": "hot", "qrCode": "...",
//      "productId": "...", "sizeId": "...", "price": 56.25,
//      "billIds": ["...", ...] }, ...]
// LOGIN_EMAIL / LOGIN_PASSWORD must work for every tenant (seeded owners).
// setup() logs in once per tenant; runs are short enough for one token.
//
// Two scenarios run side by side so a hot tenant can be measured against
// quiet neighbors in the same run:
//   HOT_VUS    VUs spread round-robin over group=hot tenants
//   QUIET_VUS  VUs spread round-robin over group=quiet tenants
// Every request is tagged tenant_group and scenario; read per-group p95
// from the summary submetrics to judge noisy-neighbor impact.

const BASE_URL = baseUrl();
const tenants = JSON.parse(open(env('TENANTS_FILE')));
const hot = tenants.filter((t) => t.group === 'hot');
const quiet = tenants.filter((t) => t.group !== 'hot');
if (hot.length === 0 || quiet.length === 0) {
  throw new Error('TENANTS_FILE needs at least one hot and one quiet tenant');
}

const duration = env('DURATION', '90s');
export const options = {
  scenarios: {
    hot_tenants: {
      executor: 'constant-vus',
      vus: Number(env('HOT_VUS', '50')),
      duration,
      exec: 'hotTraffic',
    },
    quiet_tenants: {
      executor: 'constant-vus',
      vus: Number(env('QUIET_VUS', '45')),
      duration,
      exec: 'quietTraffic',
    },
  },
  // Submetric thresholds materialize per-group and per-scenario durations
  // in the summary export; the bounds themselves only guard total collapse.
  thresholds: {
    success_rate: ['rate>0.90'],
    'http_req_duration{tenant_group:hot}': ['p(95)>=0'],
    'http_req_duration{tenant_group:quiet}': ['p(95)>=0'],
    'http_req_duration{scenario:guest_menu}': ['p(95)>=0'],
    'http_req_duration{scenario:order_submit}': ['p(95)>=0'],
    'http_req_duration{scenario:bill_close}': ['p(95)>=0'],
    'http_req_duration{scenario:dashboard}': ['p(95)>=0'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  const tokens = {};
  for (const tenant of tenants) {
    const res = http.post(
      `${BASE_URL}/t/${tenant.slug}/api/v1/auth/login`,
      JSON.stringify({
        email: env('LOGIN_EMAIL'),
        password: env('LOGIN_PASSWORD'),
      }),
      { headers: { 'Content-Type': 'application/json' } }
    );
    if (res.status !== 200) {
      throw new Error(`login failed for ${tenant.slug}: HTTP ${res.status}`);
    }
    tokens[tenant.slug] = res.json('accessToken');
  }
  return { tokens };
}

function guestMenu(tenant, tags) {
  const url = `${BASE_URL}/t/${tenant.slug}/api/v1/guest/qr/${encodeURIComponent(tenant.qrCode)}/menu`;
  const res = http.get(url, { tags: { ...tags, scenario: 'guest_menu' } });
  check(res, { 'guest menu 200': (r) => record(r, [200]) });
}

function orderSubmit(tenant, tags) {
  const res = http.post(
    `${BASE_URL}/t/${tenant.slug}/api/v1/guest/orders`,
    JSON.stringify({
      code: tenant.qrCode,
      serviceType: 'DineIn',
      guestDisplayName: 'Load Test',
      expectedTotal: tenant.price,
      lines: [
        {
          productId: tenant.productId,
          sizeId: tenant.sizeId,
          quantity: 1,
          expectedUnitPrice: tenant.price,
        },
      ],
    }),
    {
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': uniqueId('load-order'),
        'X-Guest-Device': uniqueId('load-device'),
      },
      tags: { ...tags, scenario: 'order_submit' },
    }
  );
  check(res, { 'order submit 201': (r) => record(r, [201]) });
}

function billClose(tenant, token, tags) {
  const bills = tenant.billIds || [];
  const slices = Math.max(1, Math.floor(bills.length / 10));
  const index = ((__VU - 1) % slices) * 10 + Math.floor(exec.vu.iterationInScenario / 20);
  const billId = bills[index];
  if (!billId) {
    guestMenu(tenant, tags);
    return;
  }
  const res = http.post(
    `${BASE_URL}/t/${tenant.slug}/api/v1/bills/${billId}/close`,
    JSON.stringify({ reason: 'Load test bill close' }),
    {
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${token}`,
      },
      tags: { ...tags, scenario: 'bill_close' },
    }
  );
  check(res, { 'bill close 200': (r) => record(r, [200]) });
}

function dashboard(tenant, token, tags) {
  const query = [];
  if (__ENV.FROM) query.push(`from=${encodeURIComponent(__ENV.FROM)}`);
  if (__ENV.TO) query.push(`to=${encodeURIComponent(__ENV.TO)}`);
  const suffix = query.length ? `?${query.join('&')}` : '';
  const res = http.get(`${BASE_URL}/t/${tenant.slug}/api/v1/dashboard${suffix}`, {
    headers: { Authorization: `Bearer ${token}` },
    tags: { ...tags, scenario: 'dashboard' },
  });
  check(res, { 'dashboard 200': (r) => record(r, [200]) });
}

function traffic(group, list, data) {
  const tenant = list[(__VU - 1) % list.length];
  const tags = { tenant_group: group };
  const slot = (exec.vu.iterationInScenario + __VU) % 20;
  if (slot < 14) guestMenu(tenant, tags);
  else if (slot < 18) orderSubmit(tenant, tags);
  else if (slot === 18) billClose(tenant, data.tokens[tenant.slug], tags);
  else dashboard(tenant, data.tokens[tenant.slug], tags);
  sleep(Number(env('THINK_TIME_S', '1')));
}

export function hotTraffic(data) {
  traffic('hot', hot, data);
}

export function quietTraffic(data) {
  traffic('quiet', quiet, data);
}
