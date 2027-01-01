import http from 'k6/http';
import { check, sleep } from 'k6';
import { baseUrl, env, rampStages, record, tenantSlug, thresholds, uniqueId } from './lib.js';

const BASE_URL = baseUrl();

export const options = {
  scenarios: {
    order_submit: { executor: 'ramping-vus', startVUs: 0, stages: rampStages() },
  },
  thresholds: thresholds(800),
};

export default function () {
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
  sleep(Number(env('THINK_TIME_S', '1')));
}
