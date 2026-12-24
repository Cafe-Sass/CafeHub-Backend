import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { owner } from '../fixtures/billing';
import { env, tenant } from '../fixtures/env';
import { orderWifi, paidPackage, q, qamar, voucherSummary, wifiCode } from '../fixtures/wifi';

test('Flow 11: wifi order takes one voucher, void, free cafe, new QR', async ({ request }) => {
  const paid = await wifiCode(request, env.slug2, qamar());
  const packageId = await paidPackage(request);
  const before = await voucherSummary(request, packageId);
  const key = `zz-wifi-${randomUUID()}`;

  const created = await orderWifi(request, paid.code, packageId, key);
  expect(created.status(), await created.text()).toBe(201);
  const order = await created.json();
  expect(order.status).toBe('Accepted');
  const replay = await orderWifi(request, paid.code, packageId, key);
  expect((await replay.json()).publicReference).toBe(order.publicReference);
  const after = await voucherSummary(request, packageId);
  expect(after.available).toBe(before.available - 1);
  expect(after.assigned).toBe(before.assigned + 1);

  const code = `ZZ${randomUUID().replace(/-/g, '').slice(0, 12).toUpperCase()}`;
  const imported = await request.post(q(`/wifi/packages/${packageId}/vouchers/import`), { headers: qamar(), data: { codes: [code] } });
  expect(imported.status(), await imported.text()).toBe(200);
  expect(Number((await imported.json()).added)).toBe(1);
  const voidIt = () => request.post(q(`/wifi/packages/${packageId}/vouchers/void`), { headers: qamar(), data: { code } });
  expect((await voidIt()).status()).toBe(204);
  expect((await voidIt()).status()).toBe(409);

  const free = await wifiCode(request, env.slug, owner());
  const refused = await request.post(tenant(`/guest/wifi/${free.code}/orders`), {
    headers: { 'Idempotency-Key': `zz-wifi-${randomUUID()}` },
    data: { packageId, guestDisplayName: 'ZZ Guest Wifi' },
  });
  expect(refused.status(), 'free policy has no paid orders').toBe(409);

  expect((await request.post(q(`/branches/${paid.branchId}/wifi/qr/regenerate`), { headers: qamar() })).status()).toBe(200);
  expect((await request.get(q(`/guest/wifi/${paid.code}`))).status(), 'old code').toBe(404);
});
