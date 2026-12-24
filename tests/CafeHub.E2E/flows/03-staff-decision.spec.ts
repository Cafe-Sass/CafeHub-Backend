import { test, expect } from '../fixtures/test';
import type { APIRequestContext } from '@playwright/test';
import { token } from '../fixtures/auth';
import { bearer, env, tenant } from '../fixtures/env';
import { activeTable, findInFeed, firstProduct, Guest, orderBody, type Submitted } from '../fixtures/guest';

async function placeOrder(request: APIRequestContext) {
  const table = await activeTable(request);
  const product = await firstProduct(request, table.code);
  const guest = new Guest(request);
  const created = await guest.submit(orderBody(table, product, guest.name));
  expect(created.status(), await created.text()).toBe(201);
  const order = (await created.json()) as Submitted;
  const matches = await findInFeed(request, table.branchId, Number(order.orderNumber), guest.name);
  expect(matches).toHaveLength(1);
  return { guest, order, id: matches[0].id };
}

test.describe('Flow 3: staff accepts or rejects, both sides agree', () => {
  test('accept', async ({ request }) => {
    const { guest, order, id } = await placeOrder(request);
    const headers = bearer(token('owner'));

    const accepted = await request.post(tenant(`/orders/${id}/accept`), { headers });
    expect(accepted.status()).toBe(200);
    const status = (await accepted.json()).status;
    expect(status).toBe('Accepted');

    expect((await guest.track(order.publicReference)).status).toBe(status);
    const staffView = await request.get(tenant(`/orders/${id}`), { headers });
    expect((await staffView.json()).status).toBe(status);

    expect((await request.post(tenant(`/orders/${id}/accept`), { headers })).status()).toBe(409);
    expect((await request.post(tenant(`/orders/${id}/reject`), { headers, data: { reason: 'ZZ_TEST too late' } })).status()).toBe(409);
  });

  test('reject with a reason the guest can read', async ({ request }) => {
    const { guest, order, id } = await placeOrder(request);
    const headers = bearer(token('owner'));
    const reject = (reason: string) => request.post(tenant(`/orders/${id}/reject`), { headers, data: { reason } });

    expect((await reject('')).status()).toBe(400);
    expect((await reject('ZZ_TEST out of stock')).status()).toBe(200);

    const tracked = await guest.track(order.publicReference);
    expect(tracked.status).toBe('Rejected');
    expect(tracked.rejectionReason).toBe('ZZ_TEST out of stock');
    expect((await request.post(tenant(`/orders/${id}/accept`), { headers })).status()).toBe(409);
  });

  test('the other cafe cannot touch or read the order', async ({ request }) => {
    const { order, id } = await placeOrder(request);
    const accept = await request.post(tenant(`/orders/${id}/accept`, env.slug2), { headers: bearer(token('ownerQamar')) });
    expect(accept.status()).toBe(404);
    expect((await request.get(tenant(`/guest/orders/${order.publicReference}`, env.slug2))).status()).toBe(404);
  });
});
