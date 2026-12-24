import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import type { APIRequestContext } from '@playwright/test';
import { activeTable, findInFeed, firstProduct, Guest, orderBody, type Submitted } from '../fixtures/guest';
import { tenant } from '../fixtures/env';

test.describe('Flow 2: guest scans the QR and orders', () => {
  test('scan, menu, order, replay, track, and the staff sees it once', async ({ request }) => {
    const table = await activeTable(request);
    const info = await request.get(tenant(`/guest/qr/${table.code}`));
    expect(info.status()).toBe(200);
    expect((await info.json()).tableId).toBe(table.tableId);

    const product = await firstProduct(request, table.code);
    const guest = new Guest(request);
    const body = orderBody(table, product, guest.name, 2);
    const key = `zz-replay-${randomUUID()}`;

    const created = await guest.submit(body, key);
    expect(created.status(), await created.text()).toBe(201);
    const order = (await created.json()) as Submitted;
    expect(Number(order.totalAmount)).toBeCloseTo(product.price * 2, 2);

    const replay = await guest.submit(body, key);
    expect([200, 201]).toContain(replay.status());
    expect((await replay.json()).publicReference).toBe(order.publicReference);

    const changed = await guest.submit(orderBody(table, product, guest.name, 3), key);
    expect(changed.status(), 'same key with a different body').toBe(409);

    const tracked = await guest.track(order.publicReference);
    expect(tracked.status).toBe(order.status);
    expect(Number(tracked.totalAmount)).toBeCloseTo(product.price * 2, 2);

    expect(await findInFeed(request, table.branchId, Number(order.orderNumber), guest.name)).toHaveLength(1);
  });

  test('bad orders are refused', async ({ request }) => {
    const table = await activeTable(request);
    const product = await firstProduct(request, table.code);
    const guest = new Guest(request);
    const good = orderBody(table, product, guest.name);

    expect((await guest.submit({ ...good, expectedTotal: product.price + 1 })).status(), 'wrong total').toBe(409);
    expect((await guest.submit(good, null)).status(), 'missing Idempotency-Key').toBe(400);

    expect((await guest.submit({ ...good, code: 'zz-no-such-code' })).status(), 'malformed code (not 22 characters)').toBe(400);
    expect((await guest.submit({ ...good, code: 'A'.repeat(22) })).status(), 'well formed unknown code').toBe(404);
  });
});
