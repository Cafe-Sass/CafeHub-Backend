import { test, expect } from '../fixtures/test';
import { acceptedOrder, idem, owner } from '../fixtures/billing';
import { dashboard, numbers, range } from '../fixtures/dashboard';
import { tenant } from '../fixtures/env';

test('Flow 15: dashboard reacts to a paid order (sales, collected and orders move by exactly that order)', async ({ request }) => {
  const before = await dashboard(request);
  const o = await acceptedOrder(request);
  const paid = await request.post(tenant(`/bills/${o.billId}/payments/cash`), { headers: { ...owner(), ...idem('cash') }, data: { amount: o.total, orderId: o.orderId } });
  expect(paid.status()).toBe(200);
  const after = await dashboard(request);

  console.log(`INFO order total ${o.total} | before ${JSON.stringify(numbers(before))} | after ${JSON.stringify(numbers(after))}`);
  expect(numbers(after).sales - numbers(before).sales).toBeCloseTo(o.total, 2);
  expect(numbers(after).collected - numbers(before).collected).toBeCloseTo(o.total, 2);
  expect(numbers(after).orders - numbers(before).orders).toBe(1);
  expect((await request.get(tenant(`/dashboard/leakage?${range()}`), { headers: owner() })).status()).toBe(200);
  expect((await request.get(tenant(`/insights?${range()}`), { headers: owner() })).status()).toBe(200);
});
