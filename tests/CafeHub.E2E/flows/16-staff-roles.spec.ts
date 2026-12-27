import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { authPost, token } from '../fixtures/auth';
import { owner } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';
import { newStaff } from '../fixtures/staff';

test('Flow 16: create staff, give a role, reset password, deactivate and reactivate', async ({ request }) => {
  const staff = await newStaff(request);
  const url = tenant(`/staff/${staff.id}`);
  const login = async (password: string) => (await authPost(request, tenant('/auth/login'), { email: staff.email, password })).status();
  expect(await login(staff.password)).toBe(200);

  const roles = await (await request.get(tenant('/roles'), { headers: owner() })).json();
  const code = roles.find((r: { permissionCodes: string[] }) => r.permissionCodes.length > 0).permissionCodes[0];
  const role = await request.post(tenant('/roles'), { headers: owner(), data: { name: `ZZ Role ${randomUUID().slice(0, 6)}`, permissionCodes: [code] } });
  expect(role.status(), await role.text()).toBe(201);
  const roleId = (await role.json()).id;
  expect((await request.put(`${url}/roles`, { headers: owner(), data: { roleIds: [roleId] } })).status()).toBe(204);
  expect(await (await request.get(`${url}/effective-permissions`, { headers: owner() })).json()).toContain(code);

  const newPassword = `Zz!8${randomUUID()}`;
  const reset = (headers: Record<string, string>) => request.post(`${url}/reset-password`, { headers, data: { newPassword } });
  expect((await reset(bearer(token('cashier')))).status()).toBe(403);
  expect([200, 204]).toContain((await reset(owner())).status());
  expect(await login(staff.password), 'old password').toBe(401);
  expect(await login(newPassword)).toBe(200);

  expect([200, 204]).toContain((await request.post(`${url}/deactivate`, { headers: owner() })).status());
  expect(await login(newPassword), 'deactivated account').toBe(401);
  expect([200, 204]).toContain((await request.post(`${url}/reactivate`, { headers: owner() })).status());

  expect((await request.put(`${url}/roles`, { headers: owner(), data: { roleIds: [] } })).status()).toBe(204);
  expect((await request.delete(tenant(`/roles/${roleId}`), { headers: owner() })).status()).toBe(204);
});
