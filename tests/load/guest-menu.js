import http from 'k6/http';
import { check, sleep } from 'k6';
import { baseUrl, env, rampStages, record, tenantSlug, thresholds } from './lib.js';

const BASE_URL = baseUrl();

export const options = {
  scenarios: {
    guest_menu: { executor: 'ramping-vus', startVUs: 0, stages: rampStages() },
  },
  thresholds: thresholds(500),
};

export default function () {
  const url = `${BASE_URL}/t/${tenantSlug()}/api/v1/guest/qr/${encodeURIComponent(env('QR_CODE'))}/menu`;
  const res = http.get(url, { tags: { scenario: 'guest_menu' } });
  check(res, { 'guest menu 200': (r) => record(r, [200]) });
  sleep(Number(env('THINK_TIME_S', '1')));
}
