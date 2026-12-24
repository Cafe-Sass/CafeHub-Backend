import { test, expect } from '../fixtures/test';
import type { APIRequestContext } from '@playwright/test';
import { authPost, login, loginUrl, token } from '../fixtures/auth';
import { bearer, env, secret, tenant, type Role } from '../fixtures/env';

test.describe('Flow 1: login, refresh, logout, RBAC', () => {
  for (const role of Object.keys(env.emails) as Role[]) {
    test(`${role} has a working session for the right cafe`, async ({ request }) => {
      const slug = role === 'ownerQamar' ? env.slug2 : env.slug;
      const me = await request.get(tenant('/me', slug), { headers: bearer(token(role)) });
      expect(me.status()).toBe(200);
      const body = await me.json();
      expect(body.email).toBe(env.emails[role]);
      expect(body.tenantSlug).toBe(slug);
    });
  }

  test('super admin has a working session', async ({ request }) => {
    const me = await request.get('/api/v1/admin/me', { headers: bearer(token('admin')) });
    expect(me.status()).toBe(200);
  });

  test('no token is 401', async ({ request }) => {
    expect((await request.get(tenant('/me'))).status()).toBe(401);
  });

  test('unknown account is 401', async ({ request }) => {
    const response = await authPost(request, loginUrl('owner'), { email: 'zz-nobody@demo-nagma.test', password: secret('DEMOPW') });
    expect(response.status()).toBe(401);
  });

  test('a token of one cafe is 404 on the other cafe', async ({ request }) => {
    const response = await request.get(tenant('/branches', env.slug2), { headers: bearer(token('owner')) });
    expect(response.status()).toBe(404);
  });

  test('role presets: owner 200, cashier 403', async ({ request }) => {
    expect((await request.get(tenant('/role-presets'), { headers: bearer(token('owner')) })).status()).toBe(200);
    expect((await request.get(tenant('/role-presets'), { headers: bearer(token('cashier')) })).status()).toBe(403);
  });

  test('refresh rotates, and reusing the old token kills the whole family', async ({ request }) => {
    const first = await login(request, 'manager');
    const rotated = await authPost(request, tenant('/auth/refresh'), { refreshToken: first.refreshToken });
    expect(rotated.status()).toBe(200);
    const second = await rotated.json();
    expect(second.refreshToken).not.toBe(first.refreshToken);

    const reuse = await authPost(request, tenant('/auth/refresh'), { refreshToken: first.refreshToken });
    expect(reuse.status()).toBe(401);
    const afterReuse = await authPost(request, tenant('/auth/refresh'), { refreshToken: second.refreshToken });
    expect(afterReuse.status()).toBe(401);
  });

  test('logout is 204 and the refresh token stops working', async ({ request }) => {
    const session = await login(request, 'manager');
    const out = await authPost(request, tenant('/auth/logout'), { refreshToken: session.refreshToken }, bearer(session.accessToken));
    expect(out.status()).toBe(204);
    const refresh = await authPost(request, tenant('/auth/refresh'), { refreshToken: session.refreshToken });
    expect(refresh.status()).toBe(401);
  });
});
