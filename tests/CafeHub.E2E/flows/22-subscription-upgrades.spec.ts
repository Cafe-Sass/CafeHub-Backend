import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { owner } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';

// Renewal and provisioning need a brand new tenant database, so only the safe parts run here.
test('Flow 22 and 24: subscription reads and refusals, schema upgrade of an unknown tenant', async ({ request }) => {
  const current = await request.get(tenant('/subscription'), { headers: owner() });
  console.log(`INFO nagma subscription: ${current.status()}`);
  expect([200, 404]).toContain(current.status());
  expect([200, 404]).toContain((await request.get(tenant('/subscription/history'), { headers: owner() })).status());
  expect([403, 404]).toContain((await request.get(tenant('/subscription'), { headers: bearer(token('cashier')) })).status());

  const next = (planVersionId: string) => request.put(tenant('/subscription/next-plan'), { headers: owner(), data: { planVersionId } });
  expect((await next('00000000-0000-4000-8000-0000000000bb')).status()).toBe(404);
  expect([400, 422]).toContain((await next('not-a-guid')).status());

  const unknown = '00000000-0000-0000-0000-0000000000aa';
  const admin = bearer(token('admin'));
  expect([400, 404]).toContain((await request.get(`/api/v1/admin/tenants/${unknown}/subscription`, { headers: admin })).status());
  expect([400, 404, 409]).toContain((await request.post(`/api/v1/admin/tenants/${unknown}/schema-upgrades`, { headers: admin })).status());
});
