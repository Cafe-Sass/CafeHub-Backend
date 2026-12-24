import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { owner } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';

test('Flow 12: a working day of attendance, by QR and by device', async ({ request }) => {
  const cashier = bearer(token('cashier'));
  const me = await (await request.get(tenant('/me'), { headers: cashier })).json();
  const settings = async () => (await request.get(tenant('/attendance/settings'), { headers: owner() })).json();
  const setMode = async (mode: string) => {
    const { mode: now, concurrencyToken } = await settings();
    if (now === mode) return;
    const response = await request.put(tenant('/attendance/settings'), { headers: owner(), data: { mode, concurrencyToken } });
    expect(response.status(), await response.text()).toBe(200);
  };
  const original = (await settings()).mode;

  try {
    await setMode('Qr');
    const qr = await request.post(tenant(`/attendance/branches/${me.branchId}/qr`), { headers: owner() });
    expect(qr.status(), await qr.text()).toBe(200);
    const data = { token: (await qr.json()).token };
    const scan = (headers: Record<string, string>) => request.post(tenant('/attendance/scan'), { headers, data });
    expect((await scan(owner())).status(), 'owner has no branch').toBe(403);
    expect((await scan(cashier)).status()).toBe(200);
    expect((await scan(cashier)).status(), 'a QR token works once').toBe(400);

    const day = (offset: number) => new Date(Date.now() + offset * 86_400_000).toISOString().slice(0, 10);
    const history = await request.get(tenant(`/attendance?BranchId=${me.branchId}&From=${day(-1)}&To=${day(1)}&PageSize=50`), { headers: owner() });
    expect(history.status()).toBe(200);
    expect((await history.json()).items.some((r: { staffId: string }) => r.staffId === me.userId), 'cashier in the history').toBeTruthy();

    await setMode('Device');
    const device = await request.post(tenant('/attendance/devices'), { headers: owner(), data: { branchId: me.branchId, name: 'ZZ E2E Device' } });
    expect(device.status()).toBe(201);
    const { id, key } = await device.json();
    const deviceCode = `ZZ${Date.now().toString().slice(-8)}`;
    const linked = await request.put(tenant('/attendance/devices/codes'), { headers: owner(), data: { branchId: me.branchId, staffId: me.userId, deviceCode } });
    expect(linked.status(), await linked.text()).toBe(200);

    const event = { eventId: `zz-ev-${randomUUID()}`, code: deviceCode, occurredAt: new Date().toISOString(), direction: 'In' };
    const send = () => request.post(tenant('/connector/attendance/events'), { headers: { 'X-Connector-Key': key }, data: { events: [event] } });
    const first = await send();
    expect(first.status()).toBe(200);
    expect((await first.json()).outcomes[0].outcome).toBe('Processed');
    expect((await (await send()).json()).outcomes[0].outcome).toBe('Duplicate');

    expect((await request.post(tenant(`/attendance/devices/${id}/revoke`), { headers: owner(), data: { branchId: me.branchId } })).status()).toBe(200);
    expect((await send()).status()).toBe(401);
  } finally {
    await setMode(original);
  }
});
