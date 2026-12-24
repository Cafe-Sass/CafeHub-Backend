import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { acceptedOrder, freeTable, owner } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';
import { firstProduct } from '../fixtures/guest';
import { assignStation } from '../fixtures/kitchen';

test('Flow 10: station, print job, three failures, requeue, success', async ({ request }) => {
  const table = await freeTable(request);
  const product = await firstProduct(request, table.code);
  const branch = tenant(`/branches/${table.branchId}`);

  await assignStation(request, table.branchId, product.productId);

  const created = await request.post(`${branch}/print-connectors`, { headers: owner(), data: { name: 'ZZ E2E Connector' } });
  expect(created.status()).toBe(201);
  const connector = await created.json();
  const key = { 'X-Connector-Key': connector.key as string };

  const order = await acceptedOrder(request);
  const jobs = async () => (await request.get(`${branch}/print-jobs`, { headers: owner() })).json();
  const ours = (await jobs()).find((j: { sourceId: string }) => j.sourceId === order.orderId);
  expect(ours, 'accepting the order created a print job').toBeTruthy();
  const state = async () => (await jobs()).find((j: { id: string }) => j.id === ours.id);

  /** Claims jobs until ours comes up, finishing every other job, then reports ours. */
  async function handle(result: 'failed' | 'succeeded') {
    for (let i = 0; i < 25; i++) {
      const claim = await request.post(tenant('/connector/print/claim'), { headers: key });
      expect(claim.status(), 'claim').toBe(200);
      const job = await claim.json();
      const action = job.id === ours.id ? result : 'succeeded';
      const report = await request.post(tenant(`/connector/print/jobs/${job.id}/${action}`), {
        headers: key,
        ...(action === 'failed' ? { data: { errorCode: 'PrinterOffline' } } : {}),
      });
      expect(report.status()).toBe(200);
      if (job.id === ours.id) return;
    }
    throw new Error('Our print job was never offered');
  }

  for (let attempt = 1; attempt <= 3; attempt++) {
    await handle('failed');
    const job = await state();
    expect(Number(job.attempts)).toBe(attempt);
    expect(job.status).toBe(attempt < 3 ? 'Queued' : 'Failed');
  }

  const requeue = (headers: Record<string, string>) => request.post(`${branch}/print-jobs/${ours.id}/requeue`, { headers });
  expect((await requeue(bearer(token('barista')))).status()).toBe(403);
  expect((await requeue(owner())).status()).toBe(200);
  expect((await requeue(owner())).status(), 'already queued').toBe(409);
  await handle('succeeded');
  expect((await state()).status).toBe('Succeeded');
  expect((await request.post(`${branch}/print-jobs/${ours.id}/cancel`, { headers: owner() })).status()).toBe(409);

  expect((await request.post(`${branch}/print-connectors/${connector.id}/revoke`, { headers: owner() })).status()).toBe(200);
  expect((await request.post(tenant('/connector/print/claim'), { headers: key })).status()).toBe(401);
});
