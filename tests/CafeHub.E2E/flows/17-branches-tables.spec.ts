import { test, expect } from '../fixtures/test';
import { freeTable, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';

test('Flow 17: branch update, table QR regenerate, deactivate and reactivate', async ({ request }) => {
  const table = await freeTable(request);
  const branchUrl = tenant(`/branches/${table.branchId}`);
  const branch = await (await request.get(branchUrl, { headers: owner() })).json();
  const update = () => request.put(branchUrl, {
    headers: owner(),
    data: { name: branch.name, address: 'ZZ_TEST address', contactPhone: branch.contactPhone, openingHoursSummary: branch.openingHoursSummary, concurrencyToken: branch.concurrencyToken },
  });
  expect((await update()).status()).toBe(200);
  expect([409, 412]).toContain((await update()).status());
  expect((await (await request.get(branchUrl, { headers: owner() })).json()).address).toBe('ZZ_TEST address');

  const tableUrl = `${branchUrl}/tables/${table.tableId}`;
  const current = async () => (await request.get(tableUrl, { headers: owner() })).json();
  const regenerated = await request.post(`${tableUrl}/qr/regenerate`, { headers: owner(), data: { concurrencyToken: (await current()).concurrencyToken } });
  expect(regenerated.status(), await regenerated.text()).toBe(200);
  const code = (await current()).qrCode;
  expect(code).not.toBe(table.code);
  expect((await request.get(tenant(`/guest/qr/${table.code}`))).status(), 'old QR').toBe(404);
  expect((await request.get(tenant(`/guest/qr/${code}`))).status()).toBe(200);

  const toggle = async (action: string) =>
    request.post(`${tableUrl}/${action}`, { headers: owner(), data: { concurrencyToken: (await current()).concurrencyToken } });
  expect((await toggle('deactivate')).status()).toBe(200);
  const inactive = await request.get(tenant(`/guest/qr/${code}`));
  console.log(`INFO guest scan of an inactive table: ${inactive.status()}`);
  expect(inactive.status()).toBeGreaterThanOrEqual(400);
  expect((await toggle('reactivate')).status()).toBe(200);
  expect((await request.get(tenant(`/guest/qr/${code}`))).status()).toBe(200);
});
