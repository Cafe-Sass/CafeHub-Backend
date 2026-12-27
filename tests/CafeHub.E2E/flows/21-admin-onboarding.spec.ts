import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { authPost, token } from '../fixtures/auth';
import { bearer } from '../fixtures/env';

test('Flow 21: plan versions, and a paid cafe registration that the admin rejects', async ({ request }) => {
  const admin = bearer(token('admin'));
  const api = (path: string) => `/api/v1${path}`;
  const plans = await (await request.get(api('/admin/plans?PageSize=50'), { headers: admin })).json();
  const selectable = plans.items.find((p: { isSelectable: boolean; versions: unknown[] }) => p.isSelectable && p.versions.length > 0);
  expect(selectable, 'a selectable plan').toBeTruthy();
  const version = selectable.versions[selectable.versions.length - 1];

  const key = `zz-plan-${randomUUID().slice(0, 8)}`;
  const createPlan = () => request.post(api('/admin/plans'), { headers: admin, data: { key, name: 'ZZ E2E Plan', isSelectable: false } });
  const plan = await createPlan();
  expect(plan.status(), await plan.text()).toBe(201);
  const planId = (await plan.json()).id;
  expect([400, 409]).toContain((await createPlan()).status());
  const added = await request.post(api(`/admin/plans/${planId}/versions`), {
    headers: admin,
    data: { planId, price: version.price, currency: version.currency, period: version.period, entitlements: version.entitlements },
  });
  expect(added.status(), await added.text()).toBe(201);

  const tag = randomUUID().slice(0, 8);
  const registration = {
    ownerEmail: `zz.e2e.${tag}@local.test`,
    ownerFullName: 'ZZ E2E Owner',
    ownerPhone: '01000008001',
    cafeName: 'ZZ E2E Cafe',
    password: `Zz!9${randomUUID()}`,
    slug: `zz-e2e-${tag}`,
    planVersionId: version.planVersionId,
  };
  expect([400, 422]).toContain((await authPost(request, api('/onboarding/requests'), { ...registration, password: '1' })).status());
  const registered = await authPost(request, api('/onboarding/requests'), registration);
  expect([200, 201], await registered.text()).toContain(registered.status());
  const requestId = (await registered.json()).requestId;

  const paid = await authPost(request, api(`/onboarding/requests/${requestId}/payments`), {}, { 'Idempotency-Key': `zz-onb-${randomUUID()}` });
  expect(paid.status(), await paid.text()).toBe(200);
  expect((await paid.json()).state).toBe('PaidAwaitingReview');

  const rejected = await request.post(api(`/admin/onboarding-requests/${requestId}/reject`), {
    headers: admin,
    data: { requestId, reason: 'ZZ_TEST reject', idempotencyKey: `zz-rej-${tag}` },
  });
  expect(rejected.status(), await rejected.text()).toBe(200);
  const review = await request.get(api(`/admin/onboarding-requests/${requestId}`), { headers: admin });
  expect((await review.json()).state).toBe('Rejected');
});
