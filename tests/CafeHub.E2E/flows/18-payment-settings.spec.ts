import { test, expect } from '../fixtures/test';
import { token } from '../fixtures/auth';
import { owner } from '../fixtures/billing';
import { bearer, tenant } from '../fixtures/env';

test('Flow 18: payment settings round trip', async ({ request }) => {
  const url = tenant('/payment-settings');
  const read = async () => (await request.get(url, { headers: owner() })).json();
  const original = await read();
  const changed = { ...original, methodLabel: 'ZZ_TEST method' };

  expect((await request.put(url, { headers: bearer(token('cashier')), data: changed })).status()).toBe(403);
  try {
    const saved = await request.put(url, { headers: owner(), data: changed });
    expect(saved.status(), await saved.text()).toBe(200);
    expect((await read()).methodLabel).toBe('ZZ_TEST method');
    expect([400, 409, 412], 'stale token').toContain((await request.put(url, { headers: owner(), data: { ...changed, methodLabel: 'ZZ_TEST stale' } })).status());
    expect((await read()).methodLabel, 'the stale write changed nothing').toBe('ZZ_TEST method');
  } finally {
    const restore = { ...original, concurrencyToken: (await read()).concurrencyToken };
    expect((await request.put(url, { headers: owner(), data: restore })).status()).toBe(200);
  }
});
