import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { acceptedOrder, idem, owner, readBill } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';

test.describe('Flow 5: cash payment, close, receipt', () => {
  test('totals stay consistent from the order to the receipt', async ({ request }) => {
    const o = await acceptedOrder(request, 2);
    const url = tenant(`/bills/${o.billId}/payments/cash`);
    const pay = (amount: number, headers: Record<string, string>) => request.post(url, { headers, data: { amount, orderId: o.orderId } });

    let bill = await readBill(request, o.billId);
    expect(Number(bill.totalAmount)).toBeCloseTo(o.total, 2);
    expect(Number(bill.remainingAmount)).toBeCloseTo(o.total, 2);

    expect((await pay(0, { ...owner(), ...idem('cash') })).status()).toBe(400);
    expect((await pay(o.total + 1000, { ...owner(), ...idem('cash') })).status()).toBe(409);
    expect((await pay(o.total, idem('cash'))).status()).toBe(401);
    expect((await pay(o.total, { ...bearer(token('barista')), ...idem('cash') })).status()).toBe(403);

    const headers = { ...owner(), ...idem('cash') };
    const paid = await pay(o.total, headers);
    expect(paid.status(), await paid.text()).toBe(200);
    const paymentId = (await paid.json()).paymentId;
    const replay = await pay(o.total, headers);
    expect([200, 201]).toContain(replay.status());
    expect((await replay.json()).paymentId).toBe(paymentId);
    expect((await pay(o.total, { ...owner(), ...idem('cash') })).status(), 'paying again').toBe(409);

    bill = await readBill(request, o.billId);
    expect(Number(bill.paidAmount)).toBeCloseTo(o.total, 2);
    expect(Number(bill.remainingAmount)).toBeCloseTo(0, 2);

    const closed = await request.post(tenant(`/bills/${o.billId}/close`), { headers: owner(), data: { reason: 'ZZ_TEST close' } });
    expect(closed.status(), await closed.text()).toBe(200);
    const after = await closed.json();
    expect(after.status).toBe('Closed');
    expect(after.receiptId).toBeTruthy();

    const staffReceipt = await request.get(tenant(`/receipts/${after.receiptId}`), { headers: owner() });
    expect(staffReceipt.status()).toBe(200);
    const guestReceipt = await request.get(tenant(`/guest/receipts/${o.billRef}`));
    expect(guestReceipt.status()).toBe(200);
    const receipt = await guestReceipt.json();
    expect(receipt.receiptNumber).toBe((await staffReceipt.json()).receiptNumber);
    expect(Number(receipt.paidAmount)).toBeCloseTo(o.total, 2);
  });
});
