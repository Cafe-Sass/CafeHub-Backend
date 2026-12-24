import { randomUUID } from 'node:crypto';
import { expect, type APIRequestContext } from '@playwright/test';
import { token } from './auth';
import { bearer, tenant } from './env';
import { activeTable, findInFeed, firstProduct, Guest, orderBody, type Product, type Submitted, type Table } from './guest';

export const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhWpBXwAAAABJRU5ErkJggg==', 'base64');
export const image = (name = 'zz_proof.png') => ({ name, mimeType: 'image/png', buffer: png });
export const idem = (tag: string) => ({ 'Idempotency-Key': `zz-${tag}-${randomUUID()}` });
export const owner = () => bearer(token('owner'));

/** A table without an open bill, so the totals of a test are its own. */
export async function freeTable(request: APIRequestContext): Promise<Table> {
  const { branchId } = await activeTable(request);
  const tables = await request.get(tenant(`/branches/${branchId}/tables?PageSize=50`), { headers: owner() });
  const bills = await request.get(tenant(`/bills?BranchId=${branchId}&PageSize=100`), { headers: owner() });
  expect(tables.status()).toBe(200);
  expect(bills.status()).toBe(200);
  const busy = new Set((await bills.json()).items.filter((b: { status: string }) => b.status !== 'Closed').map((b: { tableId: string }) => b.tableId));
  type Row = { id: string; status: string; qrCode: string | null };
  const usable = (await tables.json()).items.filter((t: Row) => t.status.toLowerCase() === 'active' && t.qrCode);
  let free = usable.find((t: Row) => !busy.has(t.id));
  if (!free) {
    // Earlier tests left every table with an open bill: close one and reuse its table.
    free = usable[0];
    const open = (await bills.json()).items.filter((b: { status: string; tableId: string }) => b.status !== 'Closed' && b.tableId === free.id);
    for (const bill of open) {
      const closed = await request.post(tenant(`/bills/${bill.id}/close`), { headers: owner(), data: { reason: 'ZZ_TEST table cleanup' } });
      expect(closed.status(), 'close a bill to free the table').toBe(200);
    }
  }
  return { branchId, tableId: free.id, code: free.qrCode };
}

export type AcceptedOrder = {
  guest: Guest;
  table: Table;
  product: Product;
  total: number;
  orderId: string;
  orderRef: string;
  billId: string;
  billRef: string;
};

/** Guest orders, the owner accepts, and the resulting bill is looked up from both sides. */
export async function acceptedOrder(request: APIRequestContext, quantity = 1): Promise<AcceptedOrder> {
  const table = await freeTable(request);
  const product = await firstProduct(request, table.code);
  const guest = new Guest(request);
  const created = await guest.submit(orderBody(table, product, guest.name, quantity));
  expect(created.status(), await created.text()).toBe(201);
  const order = (await created.json()) as Submitted;
  const [match] = await findInFeed(request, table.branchId, Number(order.orderNumber), guest.name);
  expect(match, 'order in the staff feed').toBeTruthy();
  expect((await request.post(tenant(`/orders/${match.id}/accept`), { headers: owner() })).status()).toBe(200);

  const billRef = (await guest.track(order.publicReference)).billReference as string;
  expect(billRef, 'the accepted order has a bill').toBeTruthy();
  const bills = await request.get(tenant(`/bills?BranchId=${table.branchId}&PageSize=100`), { headers: owner() });
  const bill = (await bills.json()).items.find((b: { publicReference: string }) => b.publicReference === billRef);
  expect(bill, 'bill visible to the staff').toBeTruthy();
  return { guest, table, product, total: product.price * quantity, orderId: match.id, orderRef: order.publicReference, billId: bill.id, billRef };
}

export async function readBill(request: APIRequestContext, billId: string) {
  const response = await request.get(tenant(`/bills/${billId}`), { headers: owner() });
  expect(response.status()).toBe(200);
  return response.json();
}

export function uploadProof(request: APIRequestContext, billRef: string, amount: number, file = image()) {
  return request.post(tenant(`/guest/bills/${billRef}/payment-proofs`), {
    headers: idem('proof'),
    multipart: { Image: file, ClaimedAmount: String(amount), Note: 'ZZ_TEST proof' },
  });
}

/** An accepted order paid online: proof uploaded by the guest and confirmed by the owner. */
export async function paidOnline(request: APIRequestContext) {
  const order = await acceptedOrder(request);
  const uploaded = await uploadProof(request, order.billRef, order.total);
  expect(uploaded.status(), await uploaded.text()).toBe(201);
  const paymentId = (await uploaded.json()).paymentId as string;
  const confirmed = await request.post(tenant(`/payments/${paymentId}/confirm`), { headers: owner(), data: { amount: order.total } });
  expect(confirmed.status()).toBe(200);
  return { ...order, paymentId };
}
