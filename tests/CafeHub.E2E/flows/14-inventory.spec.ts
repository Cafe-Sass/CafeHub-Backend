import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { idem, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';
import { activeTable } from '../fixtures/guest';

test('Flow 14: receive, consume, waste, and the stock matches', async ({ request }) => {
  const { branchId } = await activeTable(request);
  const list = await (await request.get(tenant('/inventory?PageSize=20'), { headers: owner() })).json();
  const created = await request.post(tenant('/inventory'), {
    headers: owner(),
    data: { name: `ZZ_TEST_Item_${randomUUID().slice(0, 8)}`, unit: list.items[0].unit, lowStockThreshold: 2, tracksExpiry: false, nearExpiryDays: null },
  });
  expect(created.status(), await created.text()).toBe(201);
  const itemId = (await created.json()).id;

  const batch = await request.post(tenant(`/inventory/branches/${branchId}/batches`), {
    headers: { ...owner(), ...idem('batch') },
    data: { itemId, receivedQuantity: 10, receivedDate: new Date().toISOString().slice(0, 10), expiryDate: null },
  });
  expect(batch.status(), await batch.text()).toBe(201);

  const move = (type: string, quantity: number) =>
    request.post(tenant(`/branches/${branchId}/inventory/movements`), {
      headers: { ...owner(), ...idem('move') },
      data: { itemId, batchId: null, type, quantity, reason: 'ZZ_TEST' },
    });
  expect((await move('Consume', 3)).status()).toBe(200);
  expect((await move('Waste', 2)).status()).toBe(200);
  const tooMuch = await move('Consume', 100);
  console.log(`INFO consume more than stock: ${tooMuch.status()} ${(await tooMuch.text()).slice(0, 200)}`);
  expect(tooMuch.status()).toBeGreaterThanOrEqual(400);

  const batches = await (await request.get(tenant(`/inventory/branches/${branchId}/batches?PageSize=100`), { headers: owner() })).json();
  const remaining = batches.items.filter((b: { itemId: string }) => b.itemId === itemId).reduce((sum: number, b: { remainingQuantity: number }) => sum + Number(b.remainingQuantity), 0);
  expect(remaining).toBeCloseTo(5, 3);
});
