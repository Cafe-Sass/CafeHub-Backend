import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { acceptedOrder, owner, png, readBill, uploadProof } from '../fixtures/billing';
import { bearer, env, tenant } from '../fixtures/env';

test.describe('Flow 6: online payment proof', () => {
  test('confirm: paid once, image readable by the right people only', async ({ request }) => {
    const o = await acceptedOrder(request);
    const notImage = { name: 'zz.txt', mimeType: 'text/plain', buffer: Buffer.from('not an image at all') };
    expect((await uploadProof(request, o.billRef, o.total, notImage)).status()).toBe(400);

    const uploaded = await uploadProof(request, o.billRef, o.total);
    expect(uploaded.status(), await uploaded.text()).toBe(201);
    const id = (await uploaded.json()).paymentId;
    const confirm = (amount: number) => request.post(tenant(`/payments/${id}/confirm`), { headers: owner(), data: { amount } });

    expect((await confirm(0)).status()).toBe(400);
    expect((await confirm(o.total)).status()).toBe(200);
    expect((await confirm(o.total)).status(), 'second confirm is idempotent').toBe(200);
    expect((await request.post(tenant(`/payments/${id}/reject`), { headers: owner(), data: { reason: 'ZZ_TEST late' } })).status()).toBe(409);
    expect(Number((await readBill(request, o.billId)).paidAmount)).toBeCloseTo(o.total, 2);

    const url = tenant(`/payments/${id}/proof`);
    const proof = await request.get(url, { headers: owner() });
    expect(proof.status()).toBe(200);
    expect(Buffer.compare(await proof.body(), png), 'the image comes back complete').toBe(0);
    expect((await request.get(url, { headers: bearer(token('cashier')) })).status()).toBe(200);
    expect((await request.get(url, { headers: bearer(token('barista')) })).status()).toBe(403);
    expect((await request.get(url)).status()).toBe(401);
    expect((await request.get(tenant(`/payments/${id}/proof`, env.slug2), { headers: bearer(token('ownerQamar')) })).status()).toBe(404);
  });

  test('reject: nothing is paid and it cannot be confirmed later', async ({ request }) => {
    const o = await acceptedOrder(request);
    const uploaded = await uploadProof(request, o.billRef, o.total);
    expect(uploaded.status(), await uploaded.text()).toBe(201);
    const id = (await uploaded.json()).paymentId;
    const reject = (reason: string) => request.post(tenant(`/payments/${id}/reject`), { headers: owner(), data: { reason } });

    expect((await reject('')).status()).toBe(400);
    expect((await reject('ZZ_TEST wrong receipt')).status()).toBe(200);
    expect((await request.post(tenant(`/payments/${id}/confirm`), { headers: owner(), data: { amount: o.total } })).status()).toBe(409);
    expect(Number((await readBill(request, o.billId)).paidAmount)).toBeCloseTo(0, 2);
  });
});
