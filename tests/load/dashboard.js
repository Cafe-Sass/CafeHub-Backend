import http from 'k6/http';
import { check, sleep } from 'k6';
import { baseUrl, env, rampStages, record, tenantSlug, thresholds } from './lib.js';

const BASE_URL = baseUrl();

export const options = {
  scenarios: {
    dashboard: { executor: 'ramping-vus', startVUs: 0, stages: rampStages() },
  },
  thresholds: thresholds(1000),
};

export default function () {
  const query = [];
  if (__ENV.FROM) query.push(`from=${encodeURIComponent(__ENV.FROM)}`);
  if (__ENV.TO) query.push(`to=${encodeURIComponent(__ENV.TO)}`);
  if (__ENV.BRANCH_ID) query.push(`branchId=${encodeURIComponent(__ENV.BRANCH_ID)}`);
  const suffix = query.length ? `?${query.join('&')}` : '';
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/dashboard${suffix}`;
  const res = http.get(url, {
    headers: { Authorization: `Bearer ${env('ACCESS_TOKEN')}` },
    tags: { scenario: 'dashboard' },
  });
  check(res, { 'dashboard 200': (r) => record(r, [200]) });
  sleep(Number(env('THINK_TIME_S', '1')));
}
