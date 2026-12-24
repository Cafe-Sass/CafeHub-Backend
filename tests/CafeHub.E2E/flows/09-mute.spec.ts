import { test, expect } from '../fixtures/test';
import { owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';
import { activeTable, findInFeed, firstProduct, Guest, orderBody } from '../fixtures/guest';

test('Flow 9: a muted device disappears from the staff feed until the mute is lifted', async ({ request }) => {
  const table = await activeTable(request);
  const product = await firstProduct(request, table.code);
  const guest = new Guest(request);
  const submit = async () => {
    const response = await guest.submit(orderBody(table, product, guest.name));
    expect(response.status(), await response.text()).toBe(201);
    return response.json();
  };

  const first = await submit();
  const [match] = await findInFeed(request, table.branchId, Number(first.orderNumber), guest.name);
  const muted = await request.post(tenant('/guest-mutes'), { headers: owner(), data: { orderId: match.id, reason: 'ZZ_TEST spam', expiryHours: 1 } });
  expect(muted.status(), await muted.text()).toBe(201);
  const muteId = (await muted.json()).id;

  const hidden = await submit();
  expect(await findInFeed(request, table.branchId, Number(hidden.orderNumber), guest.name), 'hidden by default').toHaveLength(0);
  const all = await request.get(tenant(`/orders?BranchId=${table.branchId}&PageSize=100&IncludeMuted=true`), { headers: owner() });
  const shown = (await all.json()).items.find((o: { orderNumber: number; guestDisplayName: string }) => Number(o.orderNumber) === Number(hidden.orderNumber) && o.guestDisplayName === guest.name);
  expect(shown, 'visible with IncludeMuted').toBeTruthy();
  expect((await request.post(tenant(`/orders/${shown.id}/reject`), { headers: owner(), data: { reason: 'ZZ_TEST muted' } })).status()).toBe(200);

  const lift = () => request.post(tenant(`/guest-mutes/${muteId}/lift`), { headers: owner() });
  expect((await lift()).status()).toBe(200);
  expect((await lift()).status(), 'lifting twice is a no-op').toBe(200);
  const visible = await submit();
  expect(await findInFeed(request, table.branchId, Number(visible.orderNumber), guest.name)).toHaveLength(1);
});
