import { expect, type APIRequestContext } from '@playwright/test';
import { owner } from './billing';
import { tenant } from './env';

/** Routes a product to a kitchen station, so that accepting its order creates a print job. */
export async function assignStation(request: APIRequestContext, branchId: string, productId: string) {
  const branch = tenant(`/branches/${branchId}`);
  const routes = await (await request.get(`${branch}/print-routes`, { headers: owner() })).json();
  const stations = await (await request.get(`${branch}/stations?PageSize=50`, { headers: owner() })).json();
  const stationList = Array.isArray(stations) ? stations : stations.items;
  const stationId = routes.find((r: { stationId: string | null }) => r.stationId)?.stationId ?? stationList[0]?.id;
  expect(stationId, 'a station to route to').toBeTruthy();

  const url = `${branch}/menu/products/${productId}/station-assignment`;
  const current = await request.get(url, { headers: owner() });
  expect(current.status(), await current.text()).toBe(200);
  const assigned = await request.put(url, { headers: owner(), data: { stationId, concurrencyToken: (await current.json()).concurrencyToken } });
  expect(assigned.status(), await assigned.text()).toBe(200);
}
