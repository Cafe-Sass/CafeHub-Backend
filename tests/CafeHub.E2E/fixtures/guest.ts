import { randomUUID } from 'node:crypto';
import { expect, type APIRequestContext } from '@playwright/test';
import type { paths } from '../types/api';
import { token } from './auth';
import { bearer, tenant } from './env';

type Json<T> = T extends { content: { 'application/json': infer B } } ? B : never;
export type GuestOrderBody = Json<paths['/t/{slug}/api/v1/guest/orders']['post']['requestBody']>;
export type Submitted = Json<paths['/t/{slug}/api/v1/guest/orders']['post']['responses'][201]>;
export type Tracked = Json<paths['/t/{slug}/api/v1/guest/orders/{publicReference}']['get']['responses'][200]>;
export type Feed = Json<paths['/t/{slug}/api/v1/orders']['get']['responses'][200]>;

export type Table = { branchId: string; tableId: string; code: string };
export type Product = { productId: string; sizeId: string; price: number };

/** Guest names must not contain digits. */
export function guestName(): string {
  const letters = randomUUID().replace(/[^a-f]/g, '').padEnd(6, 'a').slice(0, 6);
  return `ZZ Guest ${letters}`;
}

export async function activeTable(request: APIRequestContext): Promise<Table> {
  const headers = bearer(token('owner'));
  const branches = await request.get(tenant('/branches?PageSize=50'), { headers });
  expect(branches.status()).toBe(200);
  for (const branch of (await branches.json()).items) {
    if (String(branch.lifecycleStatus).toLowerCase() !== 'active') continue;
    const tables = await request.get(tenant(`/branches/${branch.id}/tables?PageSize=50`), { headers });
    expect(tables.status()).toBe(200);
    const table = (await tables.json()).items.find((t: { status: string; qrCode: string | null }) => t.status.toLowerCase() === 'active' && t.qrCode);
    if (table) return { branchId: branch.id, tableId: table.id, code: table.qrCode };
  }
  throw new Error('No active table with a QR code');
}

export async function firstProduct(request: APIRequestContext, code: string): Promise<Product> {
  const menu = await request.get(tenant(`/guest/qr/${code}/menu?PageSize=50`));
  expect(menu.status()).toBe(200);
  const item = (await menu.json()).items.find((p: { name: string; sizes: unknown[] }) => p.sizes.length > 0 && !p.name.startsWith('ZZ'));
  expect(item, 'a menu product with a size').toBeTruthy();
  return { productId: item.id, sizeId: item.sizes[0].id, price: Number(item.sizes[0].price) };
}

export function orderBody(table: Table, product: Product, name: string, quantity = 1): GuestOrderBody {
  return {
    code: table.code,
    serviceType: 'DineIn',
    guestDisplayName: name,
    expectedTotal: product.price * quantity,
    lines: [{ productId: product.productId, sizeId: product.sizeId, addonIds: [], quantity, expectedUnitPrice: product.price, expectedAddonPrices: [] }],
  };
}

export class Guest {
  readonly device = `zz-dev-${randomUUID()}`;
  readonly name = guestName();

  constructor(private readonly request: APIRequestContext) {}

  submit(body: GuestOrderBody, key: string | null = `zz-ord-${randomUUID()}`) {
    const headers: Record<string, string> = { 'X-Guest-Device': this.device };
    if (key) headers['Idempotency-Key'] = key;
    return this.request.post(tenant('/guest/orders'), { headers, data: body });
  }

  async track(publicReference: string): Promise<Tracked> {
    const response = await this.request.get(tenant(`/guest/orders/${publicReference}`));
    expect(response.status(), 'guest tracks the order').toBe(200);
    return (await response.json()) as Tracked;
  }
}

/** Order numbers repeat across days, so a match needs the number and the guest name. */
export async function findInFeed(request: APIRequestContext, branchId: string, orderNumber: number, name: string) {
  const response = await request.get(tenant(`/orders?BranchId=${branchId}&PageSize=100`), { headers: bearer(token('owner')) });
  expect(response.status(), 'staff feed').toBe(200);
  const feed = (await response.json()) as Feed;
  return feed.items.filter((o) => Number(o.orderNumber) === Number(orderNumber) && o.guestDisplayName === name);
}
