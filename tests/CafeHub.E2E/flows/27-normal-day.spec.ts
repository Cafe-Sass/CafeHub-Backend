import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { acceptedOrder, freeTable, idem, image, owner, readBill, uploadProof, type AcceptedOrder } from '../fixtures/billing';
import { dashboard, numbers } from '../fixtures/dashboard';
import { bearer, tenant } from '../fixtures/env';
import { findInFeed, firstProduct, Guest, guestName, orderBody } from '../fixtures/guest';

test('Flow 27: a normal day in one cafe', async ({ request }) => {
  const start = numbers(await dashboard(request));
  const orders: AcceptedOrder[] = [];
  let assistedTotal = 0;
  const close = async (billId: string) => {
    const response = await request.post(tenant(`/bills/${billId}/close`), { headers: owner(), data: { reason: 'ZZ_TEST end of day' } });
    expect(response.status(), await response.text()).toBe(200);
    return response.json();
  };
  const cash = async (o: AcceptedOrder) => {
    const response = await request.post(tenant(`/bills/${o.billId}/payments/cash`), { headers: { ...owner(), ...idem('cash') }, data: { amount: o.total, orderId: o.orderId } });
    expect(response.status(), await response.text()).toBe(200);
  };

  await test.step('morning: four tables order and are accepted', async () => {
    for (const quantity of [1, 2, 1, 3]) orders.push(await acceptedOrder(request, quantity));
  });

  await test.step('one order is rejected', async () => {
    const table = await freeTable(request);
    const guest = new Guest(request);
    const created = await guest.submit(orderBody(table, await firstProduct(request, table.code), guest.name));
    const order = await created.json();
    const [match] = await findInFeed(request, table.branchId, Number(order.orderNumber), guest.name);
    expect((await request.post(tenant(`/orders/${match.id}/reject`), { headers: owner(), data: { reason: 'ZZ_TEST finished' } })).status()).toBe(200);
    expect((await guest.track(order.publicReference)).status).toBe('Rejected');
  });

  await test.step('the captain orders for a table', async () => {
    const table = await freeTable(request);
    const { code: _code, ...body } = orderBody(table, await firstProduct(request, table.code), guestName());
    const created = await request.post(tenant('/orders/assisted'), { headers: { ...bearer(token('captain')), ...idem('assisted') }, data: { ...body, tableId: table.tableId } });
    expect(created.status(), await created.text()).toBe(201);
    assistedTotal = Number((await created.json()).totalAmount);
  });

  const [first, second, online, unpaid] = orders;

  await test.step('cash, online payment and a refund', async () => {
    await cash(first);
    await cash(second);
    const uploaded = await uploadProof(request, online.billRef, online.total);
    expect(uploaded.status()).toBe(201);
    const paymentId = (await uploaded.json()).paymentId;
    expect((await request.post(tenant(`/payments/${paymentId}/confirm`), { headers: owner(), data: { amount: online.total } })).status()).toBe(200);
    const refund = await request.post(tenant(`/guest/bills/${online.billRef}/refund-requests`), {
      headers: idem('refund'),
      multipart: { PaymentId: paymentId, ClaimedAmount: String(online.total), Reason: 'ZZ_TEST cold drink', Details: 'ZZ_TEST', GuestDisplayName: online.guest.name, Evidence: image() },
    });
    expect(refund.status(), await refund.text()).toBe(201);
  });

  await test.step('closing time: every bill closes with the right remainder', async () => {
    for (const o of [first, second, online, unpaid]) {
      const paid = o === unpaid ? 0 : o.total;
      const bill = await readBill(request, o.billId);
      expect(Number(bill.totalAmount)).toBeCloseTo(o.total, 2);
      expect(Number(bill.paidAmount)).toBeCloseTo(paid, 2);
      const closed = await close(o.billId);
      expect(Number(closed.remainingAmount)).toBeCloseTo(o.total - paid, 2);
      if (o === unpaid) expect(closed.receiptId).toBeFalsy();
      else expect(closed.receiptId).toBeTruthy();
    }
  });

  const end = numbers(await dashboard(request));
  console.log(`INFO normal day | before ${JSON.stringify(start)} | after ${JSON.stringify(end)}`);
  const accepted = orders.reduce((sum, o) => sum + o.total, 0) + assistedTotal;
  expect(end.sales - start.sales, 'sales = accepted order totals').toBeCloseTo(accepted, 2);
  expect(end.collected - start.collected, 'collected = confirmed payments').toBeCloseTo(first.total + second.total + online.total, 2);
  expect(end.orders - start.orders).toBe(orders.length + 1);
});
