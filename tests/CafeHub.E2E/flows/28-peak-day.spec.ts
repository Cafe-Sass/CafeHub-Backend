// Peak hour: requests are sent at the same moment on purpose, so this file does not use the paced fixture.
import { randomUUID } from 'node:crypto';
import { test, expect, type APIResponse } from '@playwright/test';
import { acceptedOrder, owner, readBill } from '../fixtures/billing';
import { env, tenant } from '../fixtures/env';
import { assignStation } from '../fixtures/kitchen';
import { activeTable, firstProduct, Guest, orderBody } from '../fixtures/guest';
import { orderWifi, paidPackage, qamar, voucherSummary, wifiCode } from '../fixtures/wifi';

const statuses = (responses: APIResponse[]) => responses.map((r) => r.status()).sort();
const noServerErrors = (responses: APIResponse[]) => expect.soft(statuses(responses).filter((s) => s >= 500), 'server errors').toEqual([]);

test('Flow 28: peak hour, nothing is lost or counted twice', async ({ request }) => {
  const table = await activeTable(request);
  const product = await firstProduct(request, table.code);
  await assignStation(request, table.branchId, product.productId);
  const bill = await acceptedOrder(request);
  const wifi = await wifiCode(request, env.slug2, qamar());
  const packageId = await paidPackage(request);
  // The golden package holds fewer than ten free vouchers, so ten new ones are added first.
  const codes = Array.from({ length: 10 }, () => `ZZ${randomUUID().replace(/-/g, '').slice(0, 12).toUpperCase()}`);
  const imported = await request.post(tenant(`/wifi/packages/${packageId}/vouchers/import`, env.slug2), { headers: qamar(), data: { codes } });
  expect(imported.status(), await imported.text()).toBe(200);
  expect(Number((await imported.json()).added)).toBe(10);
  const vouchers = await voucherSummary(request, packageId);

  console.log('waiting 61 seconds for a fresh rate limit window');
  await new Promise((done) => setTimeout(done, 61_000));

  await test.step('30 guests order at the same moment', async () => {
    const guests = Array.from({ length: 30 }, () => new Guest(request));
    const created = await Promise.all(guests.map((g) => g.submit(orderBody(table, product, g.name))));
    noServerErrors(created);
    expect(statuses(created)).toEqual(Array(30).fill(201));
    const bodies = await Promise.all(created.map((r) => r.json()));
    expect(new Set(bodies.map((b) => b.publicReference)).size).toBe(30);
    expect(new Set(bodies.map((b) => b.orderNumber)).size, 'order numbers of the same day').toBe(30);

    const feed = await (await request.get(tenant(`/orders?BranchId=${table.branchId}&PageSize=100`), { headers: owner() })).json();
    const ids = guests.map((g) => feed.items.find((o: { guestDisplayName: string }) => o.guestDisplayName === g.name)?.id);
    expect(ids.filter(Boolean)).toHaveLength(30);

    for (const id of ids.slice(0, 10)) {
      const race = await Promise.all([0, 1].map(() => request.post(tenant(`/orders/${id}/accept`), { headers: owner() })));
      console.log(`INFO accept race ${id}: ${statuses(race).join(',')}`);
      noServerErrors(race);
      expect.soft(statuses(race), 'two staff accept the same order').toEqual([200, 409]);
      const state = await (await request.get(tenant(`/orders/${id}`), { headers: owner() })).json();
      expect.soft(state.status, 'the order ends up accepted').toBe('Accepted');
    }
  });

  await test.step('the same order is sent five times at once', async () => {
    const guest = new Guest(request);
    const key = `zz-burst-${randomUUID()}`;
    const burst = await Promise.all(Array.from({ length: 5 }, () => guest.submit(orderBody(table, product, guest.name), key)));
    console.log(`INFO same key burst: ${statuses(burst).join(',')}`);
    noServerErrors(burst);
    expect.soft(statuses(burst).filter((s) => s !== 200 && s !== 201), 'every repeat gets the original order').toEqual([]);
    const made = await Promise.all(burst.filter((r) => r.ok()).map((r) => r.json()));
    expect.soft(new Set(made.map((m) => m.publicReference)).size, 'exactly one order').toBe(1);
  });

  await test.step('three cashiers take the same cash at once', async () => {
    const race = await Promise.all([0, 1, 2].map(() =>
      request.post(tenant(`/bills/${bill.billId}/payments/cash`), { headers: { ...owner(), 'Idempotency-Key': `zz-cash-${randomUUID()}` }, data: { amount: bill.total, orderId: bill.orderId } })));
    noServerErrors(race);
    console.log(`INFO cash race: ${statuses(race).join(',')}`);
    expect.soft(statuses(race)).toEqual([200, 409, 409]);
    expect.soft(Number((await readBill(request, bill.billId)).paidAmount)).toBeCloseTo(bill.total, 2);
  });

  await test.step('ten wifi orders at once get ten vouchers', async () => {
    const burst = await Promise.all(Array.from({ length: 10 }, () => orderWifi(request, wifi.code, packageId)));
    console.log(`INFO wifi burst: ${statuses(burst).join(',')}`);
    noServerErrors(burst);
    const won = burst.filter((r) => r.status() === 201).length;
    const after = await voucherSummary(request, packageId);
    expect.soft(after.assigned).toBe(vouchers.assigned + won);
    expect.soft(after.available).toBe(vouchers.available - won);
    expect.soft(won).toBe(10);
  });
});
