import { randomUUID } from 'node:crypto';
import { expect, type APIRequestContext } from '@playwright/test';
import { owner } from './billing';
import { tenant } from './env';
import { activeTable } from './guest';

/** A throwaway staff member, so password, deactivation and lockout tests never touch a golden account. */
export async function newStaff(request: APIRequestContext) {
  const { branchId } = await activeTable(request);
  const tag = randomUUID().slice(0, 8);
  const email = `zz.e2e.${tag}@demo-nagma.test`;
  const password = `Zz!9${randomUUID()}`;
  const response = await request.post(tenant('/staff'), {
    headers: owner(),
    data: { fullName: 'ZZ E2E Staff', email, phoneNumber: '01000007001', branchId, password },
  });
  expect(response.status(), await response.text()).toBe(201);
  return { id: (await response.json()).id as string, email, password, branchId };
}
