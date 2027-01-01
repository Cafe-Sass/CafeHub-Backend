import http from 'k6/http';
import { check, sleep } from 'k6';
import exec from 'k6/execution';
import { baseUrl, env, record, tenantSlug, uniqueId } from './lib.js';

// Mixed realistic traffic for capacity finding: ~70% guest menu, ~20% order
// submit, ~5% bill close, ~5% dashboard. PROFILE selects the load shape:
//   ramp   stepped increase with a hold at each step (find the knee)
//   stress continue past the knee until errors or sharp degradation
//   spike  sudden jump, hold, drop (peak-hour burst)
// Bill close consumes one seeded open bill per hit; when the BILL_IDS pool is
// exhausted those iterations fall back to guest menu so the mix stays honest
// about total load instead of failing on already-closed bills.

const BASE_URL = baseUrl();
const PROFILE = env('PROFILE', 'ramp');

const billIds = (__ENV.BILL_IDS || '')
  .split(',')
  .map((id) => id.trim())
  .filter(Boolean);

function stages() {
  if (__ENV.STAGES) {
    return __ENV.STAGES.split(',').map((part) => {
      const [duration, target] = part.split(':');
      return { duration: duration.trim(), target: Number(target) };
    });
  }
  if (PROFILE === 'spike') {
    return [
      { duration: '30s', target: Number(env('BASE_VUS', '20')) },
      { duration: env('SPIKE_RAMP', '10s'), target: Number(env('SPIKE_VUS', '300')) },
      { duration: env('SPIKE_HOLD', '1m'), target: Number(env('SPIKE_VUS', '300')) },
      { duration: '15s', target: 0 },
    ];
  }
  const steps = (PROFILE === 'stress'
    ? env('STEPS', '100,200,350,500,700,900')
    : env('STEPS', '10,50,100,200,350,500')
  )
    .split(',')
    .map((n) => Number(n.trim()));
  const hold = env('STEP_HOLD', '45s');
  const climb = env('STEP_CLIMB', '15s');
  const result = [];
  for (const target of steps) {
    result.push({ duration: climb, target });
    result.push({ duration: hold, target });
  }
  result.push({ duration: '15s', target: 0 });
  return result;
}

export const options = {
  scenarios: {
    capacity_mixed: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: stages(),
      gracefulRampDown: '10s',
    },
  },
  // Capacity runs intentionally push past comfort, so thresholds only guard
  // against total collapse; the knee is read from the per-step summary.
  thresholds: {
    success_rate: ['rate>0.90'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

function guestMenu() {
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/guest/qr/${encodeURIComponent(env('QR_CODE'))}/menu`;
  const res = http.get(url, { tags: { scenario: 'guest_menu' } });
  check(res, { 'guest menu 200': (r) => record(r, [200]) });
}

function orderSubmit() {
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/guest/orders`;
  const payload = JSON.stringify({
    code: env('QR_CODE'),
    serviceType: env('SERVICE_TYPE', 'DineIn'),
    guestDisplayName: env('GUEST_DISPLAY_NAME', 'Load Test'),
    expectedTotal: __ENV.EXPECTED_TOTAL ? Number(__ENV.EXPECTED_TOTAL) : null,
    lines: [
      {
        productId: env('PRODUCT_ID'),
        sizeId: env('SIZE_ID'),
        quantity: Number(env('QUANTITY', '1')),
        expectedUnitPrice: Number(env('EXPECTED_UNIT_PRICE')),
      },
    ],
  });
  const res = http.post(url, payload, {
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': uniqueId('load-order'),
      'X-Guest-Device': uniqueId('load-device'),
    },
    tags: { scenario: 'order_submit' },
  });
  check(res, { 'order submit 201': (r) => record(r, [201]) });
}

function billClose() {
  const billId = billIds[exec.scenario.iterationInTest];
  if (!billId) {
    guestMenu();
    return;
  }
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/bills/${billId}/close`;
  const res = http.post(
    url,
    JSON.stringify({ reason: env('CLOSE_REASON', 'Load test bill close') }),
    {
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${env('ACCESS_TOKEN')}`,
      },
      tags: { scenario: 'bill_close' },
    }
  );
  check(res, { 'bill close 200': (r) => record(r, [200]) });
}

function dashboard() {
  const query = [];
  if (__ENV.FROM) query.push(`from=${encodeURIComponent(__ENV.FROM)}`);
  if (__ENV.TO) query.push(`to=${encodeURIComponent(__ENV.TO)}`);
  const suffix = query.length ? `?${query.join('&')}` : '';
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/dashboard${suffix}`;
  const res = http.get(url, {
    headers: { Authorization: `Bearer ${env('ACCESS_TOKEN')}` },
    tags: { scenario: 'dashboard' },
  });
  check(res, { 'dashboard 200': (r) => record(r, [200]) });
}

export default function () {
  const roll = Math.random();
  if (roll < 0.7) guestMenu();
  else if (roll < 0.9) orderSubmit();
  else if (roll < 0.95) billClose();
  else dashboard();
  sleep(Number(env('THINK_TIME_S', '1')));
}
