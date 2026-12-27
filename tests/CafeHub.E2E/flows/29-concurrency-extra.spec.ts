// Requests are sent at the same moment on purpose, so this file does not use the paced fixture.
import { randomUUID } from 'node:crypto';
import { test, expect, type APIResponse } from '@playwright/test';
import { token } from '../fixtures/auth';
import { acceptedOrder, freeTable, idem, owner, readBill } from '../fixtures/billing';
import { bearer, env, tenant } from '../fixtures/env';
import { firstProduct, guestName, orderBody } from '../fixtures/guest';
import { orderWifi, paidPackage, qamar, voucherSummary, wifiCode } from '../fixtures/wifi';

const statuses = (responses: APIResponse[]) => responses.map((r) => r.status()).sort();
const notReplay = (responses: APIResponse[]) => statuses(responses).filter((s) => s !== 200 && s !== 201);
const references = async (responses: APIResponse[]) =>
  new Set((await Promise.all(responses.filter((r) => r.ok()).map((r) => r.json()))).map((b) => b.publicReference)).size;

test('Flow 29: double close, double assisted order, double wifi order', async ({ request }) => {
  const paid = await acceptedOrder(request);
  const cash = await request.post(tenant(`/bills/${paid.billId}/payments/cash`), { headers: { ...owner(), ...idem('cash') }, data: { amount: paid.total, orderId: paid.orderId } });
  expect(cash.status()).toBe(200);
  const table = await freeTable(request);
  const product = await firstProduct(request, table.code);
  const wifi = await wifiCode(request, env.slug2, qamar());
  const packageId = await paidPackage(request);
  const codes = [1, 2].map(() => `ZZ${randomUUID().replace(/-/g, '').slice(0, 12).toUpperCase()}`);
  expect((await request.post(tenant(`/wifi/packages/${packageId}/vouchers/import`, env.slug2), { headers: qamar(), data: { codes } })).status()).toBe(200);
  const vouchers = await voucherSummary(request, packageId);

  console.log('waiting 61 seconds for a fresh rate limit window');
  await new Promise((done) => setTimeout(done, 61_000));

  await test.step('the same bill is closed three times at once', async () => {
    const race = await Promise.all([0, 1, 2].map(() => request.post(tenant(`/bills/${paid.billId}/close`), { headers: owner(), data: { reason: 'ZZ_TEST race' } })));
    console.log(`INFO close race: ${statuses(race).join(',')}`);
    expect.soft(statuses(race).filter((s) => s !== 200 && s !== 409)).toEqual([]);
    expect.soft(statuses(race)).toContain(200);
    expect.soft((await readBill(request, paid.billId)).status).toBe('Closed');
  });

  await test.step('the captain sends the same assisted order four times at once', async () => {
    const { code: _code, ...body } = orderBody(table, product, guestName());
    const headers = { ...bearer(token('captain')), ...idem('assisted') };
    const burst = await Promise.all([0, 1, 2, 3].map(() => request.post(tenant('/orders/assisted'), { headers, data: { ...body, tableId: table.tableId } })));
    console.log(`INFO assisted burst: ${statuses(burst).join(',')}`);
    expect.soft(notReplay(burst)).toEqual([]);
    expect.soft(await references(burst)).toBe(1);
  });

  await test.step('a guest sends the same wifi order four times at once', async () => {
    const key = `zz-wifi-${randomUUID()}`;
    const burst = await Promise.all([0, 1, 2, 3].map(() => orderWifi(request, wifi.code, packageId, key)));
    console.log(`INFO wifi same key burst: ${statuses(burst).join(',')}`);
    expect.soft(notReplay(burst)).toEqual([]);
    expect.soft(await references(burst)).toBe(1);
    const after = await voucherSummary(request, packageId);
    expect.soft(after.assigned, 'one voucher only').toBe(vouchers.assigned + 1);
  });
});
