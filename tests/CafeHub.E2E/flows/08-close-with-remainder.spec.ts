import { test, expect } from '../fixtures/test';
import { acceptedOrder, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';

test.describe('Flow 8: close a bill that still has a remainder', () => {
  test('a reason of 3 to 256 characters is required and there is no receipt', async ({ request }) => {
    const o = await acceptedOrder(request);
    const close = (data: object) => request.post(tenant(`/bills/${o.billId}/close`), { headers: owner(), data });

    for (const data of [{}, { reason: '' }, { reason: '   ' }, { reason: 'ab' }, { reason: 'x'.repeat(300) }]) {
      expect((await close(data)).status(), JSON.stringify(data).slice(0, 40)).toBe(400);
    }

    const closed = await close({ reason: 'ZZ_TEST close with remainder' });
    expect(closed.status(), await closed.text()).toBe(200);
    const bill = await closed.json();
    expect(bill.status).toBe('Closed');
    expect(Number(bill.remainingAmount)).toBeCloseTo(o.total, 2);
    expect(bill.receiptId).toBeFalsy();
    expect((await request.get(tenant(`/bills/${o.billId}/receipt`), { headers: owner() })).status()).toBe(404);
  });
});
