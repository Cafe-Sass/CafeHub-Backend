import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { freeTable, idem } from '../fixtures/billing';
import { bearer, tenant, type Role } from '../fixtures/env';
import { findInFeed, firstProduct, guestName, orderBody } from '../fixtures/guest';

test.describe('Flow 4: assisted order', () => {
  for (const role of ['captain', 'owner'] as Role[]) {
    test(`${role} can order for a table, and a replay does not duplicate`, async ({ request }) => {
      const table = await freeTable(request);
      const product = await firstProduct(request, table.code);
      const name = guestName();
      const { code: _code, ...body } = orderBody(table, product, name);
      const data = { ...body, tableId: table.tableId };
      const headers = { ...bearer(token(role)), ...idem('assisted') };

      const created = await request.post(tenant('/orders/assisted'), { headers, data });
      expect(created.status(), await created.text()).toBe(201);
      const order = await created.json();
      const replay = await request.post(tenant('/orders/assisted'), { headers, data });
      expect([200, 201]).toContain(replay.status());
      expect((await replay.json()).publicReference).toBe(order.publicReference);
      expect(await findInFeed(request, table.branchId, Number(order.orderNumber), name)).toHaveLength(1);
    });
  }

  test('cashier and barista are 403, a wrong total is 409', async ({ request }) => {
    const table = await freeTable(request);
    const product = await firstProduct(request, table.code);
    const { code: _code, ...body } = orderBody(table, product, guestName());
    const data = { ...body, tableId: table.tableId };
    const send = (role: Role, payload: object) =>
      request.post(tenant('/orders/assisted'), { headers: { ...bearer(token(role)), ...idem('assisted') }, data: payload });

    expect((await send('cashier', data)).status()).toBe(403);
    expect((await send('barista', data)).status()).toBe(403);
    expect((await send('captain', { ...data, expectedTotal: product.price + 1 })).status()).toBe(409);
  });
});
