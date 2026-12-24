import { test, expect } from '../fixtures/test';
import { freeTable, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';
import { firstProduct, Guest, orderBody } from '../fixtures/guest';

test('Flow 13: an unavailable product disappears for the guest and cannot be ordered', async ({ request }) => {
  const table = await freeTable(request);
  const product = await firstProduct(request, table.code);
  const set = (available: boolean) =>
    request.put(tenant(`/branches/${table.branchId}/menu/availability/products/${product.productId}`), { headers: owner(), data: { available, reason: 'manual' } });
  const onMenu = async () => {
    const menu = await request.get(tenant(`/guest/qr/${table.code}/menu?PageSize=50`));
    return (await menu.json()).items.some((p: { id: string }) => p.id === product.productId);
  };

  expect((await set(false)).status()).toBe(200);
  try {
    expect(await onMenu()).toBe(false);
    const guest = new Guest(request);
    expect((await guest.submit(orderBody(table, product, guest.name))).status()).toBe(409);
  } finally {
    expect((await set(true)).status()).toBe(200);
  }
  expect(await onMenu()).toBe(true);
});
