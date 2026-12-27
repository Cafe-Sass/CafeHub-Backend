import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { authPost, token } from '../fixtures/auth';
import { bearer, tenant } from '../fixtures/env';

// The slug is fixed: cleanup_provisioned.ps1 drops exactly its database and two roles.
const slug = 'zz-prov-test';

test('Flow 23: register, pay, approve, wait until ready, and the new owner signs in', async ({ request }) => {
  test.setTimeout(420_000);
  const admin = bearer(token('admin'));
  const plans = await (await request.get('/api/v1/admin/plans?PageSize=50', { headers: admin })).json();
  const plan = plans.items.find((p: { isSelectable: boolean; versions: unknown[] }) => p.isSelectable && p.versions.length > 0);
  const email = `zz.e2e.prov.${randomUUID().slice(0, 8)}@local.test`;
  const password = `Zz!9${randomUUID()}`;

  const registered = await authPost(request, '/api/v1/onboarding/requests', {
    ownerEmail: email,
    ownerFullName: 'ZZ Prov Owner',
    ownerPhone: '01000010001',
    cafeName: 'ZZ Prov Cafe',
    password,
    slug,
    planVersionId: plan.versions[plan.versions.length - 1].planVersionId,
  });
  expect([200, 201], await registered.text()).toContain(registered.status());
  const requestId = (await registered.json()).requestId;
  const paid = await authPost(request, `/api/v1/onboarding/requests/${requestId}/payments`, {}, { 'Idempotency-Key': `zz-prov-${randomUUID()}` });
  expect(paid.status(), await paid.text()).toBe(200);

  const approved = await request.post(`/api/v1/admin/onboarding-requests/${requestId}/approve`, { headers: admin });
  expect(approved.status(), await approved.text()).toBe(200);

  let status = '';
  const deadline = Date.now() + 240_000;
  while (Date.now() < deadline && status !== 'ready' && status !== 'failed') {
    await new Promise((done) => setTimeout(done, 8_000));
    const response = await request.get(`/api/v1/onboarding/requests/${requestId}/status`);
    if (response.status() === 429) continue;
    expect(response.status()).toBe(200);
    status = (await response.json()).status;
  }
  expect(status, 'provisioning result').toBe('ready');

  const session = await authPost(request, tenant('/auth/login', slug), { email, password });
  expect(session.status(), 'new owner signs in').toBe(200);
  const headers = bearer((await session.json()).accessToken);
  expect((await request.get(tenant('/me', slug), { headers })).status()).toBe(200);
  expect((await request.get(tenant('/subscription', slug), { headers })).status()).toBe(200);
});
