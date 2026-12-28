import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { image, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';
import { activeTable } from '../fixtures/guest';

test('Flow 19: the guest sees an active banner and the logo', async ({ request }) => {
  const table = await activeTable(request);
  const title = `ZZ Banner ${randomUUID().slice(0, 6)}`;
  const day = (offset: number) => new Date(Date.now() + offset * 86_400_000).toISOString();
  const fields = { Title: title, Text: 'ZZ_TEST banner', StartsAt: day(-1), EndsAt: day(1), SortOrder: '0' };
  const create = (extra: object) => request.post(tenant('/promotions/banners'), { headers: owner(), multipart: { ...fields, ...extra } });
  const notImage = { name: 'zz.txt', mimeType: 'text/plain', buffer: Buffer.from('not an image at all') };
  const big = { name: 'zz_big.png', mimeType: 'image/png', buffer: Buffer.alloc(7 * 1024 * 1024) };

  expect([400, 422]).toContain((await create({})).status());
  expect([400, 415, 422]).toContain((await create({ Image: notImage })).status());
  // The server refuses an oversized body before reading all of it and closes the connection,
  // so the client sometimes gets a reset instead of the response. Both are a refusal.
  const oversized = await create({ Image: big }).then(
    (response) => response.status(),
    (error: Error) => {
      if (/ECONNRESET|EPIPE/.test(error.message)) return 'connection closed';
      throw error;
    },
  );
  expect([400, 413, 415, 422, 'connection closed']).toContain(oversized);
  const listed = await (await request.get(tenant(`/guest/qr/${table.code}/banners`))).json();
  expect(listed.some((b: { title: string }) => b.title === title), 'no banner from a refused upload').toBe(false);

  const created = await create({ Image: image() });
  expect(created.status(), await created.text()).toBe(201);
  const banner = await created.json();
  const seen = async () => {
    const list = await (await request.get(tenant(`/guest/qr/${table.code}/banners`))).json();
    return list.find((b: { title: string }) => b.title === title);
  };
  const shown = await seen();
  expect(shown, 'guest sees the banner').toBeTruthy();
  const path = shown.imagePath.startsWith('/') ? shown.imagePath : tenant(`/guest/media/${shown.imagePath}`);
  expect((await request.get(path)).status(), `banner image ${path}`).toBe(200);

  const toggle = async (action: string) => {
    const now = await (await request.get(tenant(`/promotions/banners/${banner.id}`), { headers: owner() })).json();
    return request.post(tenant(`/promotions/banners/${banner.id}/${action}`), { headers: owner(), data: { concurrencyToken: now.concurrencyToken } });
  };
  expect((await toggle('deactivate')).status()).toBe(200);
  expect(await seen(), 'hidden when inactive').toBeFalsy();
  expect((await toggle('reactivate')).status()).toBe(200);
  expect(await seen()).toBeTruthy();

  const logo = await request.put(tenant('/cafe-profile/logo'), { headers: owner(), multipart: { File: image('zz_logo.png') } });
  expect(logo.status(), await logo.text()).toBe(200);
  const reference = (await logo.json()).logoMediaReference;
  expect((await request.get(tenant(`/guest/media/${reference}`))).status(), 'guest reads the logo').toBe(200);
});
