import { expect, type APIRequestContext } from '@playwright/test';
import { owner } from './billing';
import { tenant } from './env';

export const range = () => {
  const day = (offset: number) => new Date(Date.now() + offset * 86_400_000).toISOString().slice(0, 10);
  return `from=${day(-1)}&to=${day(2)}`;
};

export async function dashboard(request: APIRequestContext) {
  const response = await request.get(tenant(`/dashboard?${range()}`), { headers: owner() });
  expect(response.status(), await response.text()).toBe(200);
  return response.json();
}

export const numbers = (d: { metrics: { sales: number; collected: number; orders: number } }) =>
  ({ sales: Number(d.metrics.sales), collected: Number(d.metrics.collected), orders: Number(d.metrics.orders) });
