import { randomUUID } from 'node:crypto';
import { expect, type APIRequestContext } from '@playwright/test';
import { token } from './auth';
import { bearer, env, tenant } from './env';

export const qamar = () => bearer(token('ownerQamar'));
export const q = (path: string) => tenant(path, env.slug2);

/** The wifi code is the 22 character part of the branch wifi link, not a table code. */
export async function wifiCode(request: APIRequestContext, slug: string, headers: Record<string, string>) {
  const branches = await request.get(tenant('/branches?PageSize=50', slug), { headers });
  expect(branches.status()).toBe(200);
  const branch = (await branches.json()).items.find((b: { lifecycleStatus: string }) => b.lifecycleStatus.toLowerCase() === 'active');
  const link = await request.get(tenant(`/branches/${branch.id}/wifi/qr`, slug), { headers });
  expect(link.status()).toBe(200);
  const code = String((await link.json()).url).match(/[A-Za-z0-9_-]{22}(?![A-Za-z0-9_-])/g)?.pop();
  expect(code, 'wifi code in the link').toBeTruthy();
  return { branchId: branch.id as string, code: code as string };
}

export async function paidPackage(request: APIRequestContext) {
  const response = await request.get(q('/wifi/packages?PageSize=50'), { headers: qamar() });
  expect(response.status()).toBe(200);
  const found = (await response.json()).items.find((p: { status: string }) => p.status.toLowerCase() === 'active');
  expect(found, 'an active wifi package').toBeTruthy();
  return found.id as string;
}

export async function voucherSummary(request: APIRequestContext, packageId: string) {
  const response = await request.get(q(`/wifi/packages/${packageId}/vouchers/summary`), { headers: qamar() });
  expect(response.status()).toBe(200);
  const s = await response.json();
  return { available: Number(s.available), assigned: Number(s.assigned), void: Number(s.void) };
}

export function orderWifi(request: APIRequestContext, code: string, packageId: string, key = `zz-wifi-${randomUUID()}`) {
  return request.post(q(`/guest/wifi/${code}/orders`), {
    headers: { 'Idempotency-Key': key },
    data: { packageId, guestDisplayName: 'ZZ Guest Wifi' },
  });
}
