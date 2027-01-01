import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';
import { baseUrl, env, record, tenantSlug, thresholds } from './lib.js';

const billIds = env('BILL_IDS')
  .split(',')
  .map((id) => id.trim())
  .filter(Boolean);

if (billIds.length === 0) {
  throw new Error('BILL_IDS must contain at least one seeded open bill id.');
}

const BASE_URL = baseUrl();

export const options = {
  scenarios: {
    bill_close: {
      executor: 'shared-iterations',
      vus: Math.min(Number(env('PEAK_VUS', '5')), billIds.length),
      iterations: billIds.length,
      maxDuration: env('MAX_DURATION', '5m'),
    },
  },
  thresholds: thresholds(800),
};

export default function () {
  const billId = billIds[exec.scenario.iterationInTest];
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
