import { randomUUID } from 'node:crypto';
import { test, expect } from '../fixtures/test';
import { idem, image, owner } from '../fixtures/billing';
import { tenant } from '../fixtures/env';

test('Flow 20: menu import with the fake provider, apply once, discard another', async ({ request }) => {
  const upload = async () => {
    const response = await request.post(tenant('/menu/imports'), { headers: owner(), multipart: { File: image('zz_menu.png') } });
    expect(response.status(), await response.text()).toBe(201);
    return (await response.json()).id as string;
  };
  const products = async () =>
    Number((await (await request.get(tenant('/menu/products?PageSize=1&IncludeTotalCount=true'), { headers: owner() })).json()).totalCount);

  const url = tenant(`/menu/imports/${await upload()}`);
  expect([200, 409]).toContain((await request.post(`${url}/extract`, { headers: owner() })).status());
  let items: { id: string; price: number | null }[] = [];
  await expect.poll(async () => (items = await (await request.get(`${url}/items`, { headers: owner() })).json()).length, { timeout: 30_000 }).toBeGreaterThan(0);

  const tag = randomUUID().slice(0, 6);
  for (const [index, item] of items.entries()) {
    const edited = await request.put(`${url}/items/${item.id}`, {
      headers: owner(),
      data: { categoryName: `ZZ Import ${tag}`, parentCategoryName: null, productName: `ZZ Item ${tag} ${index}`, sizeName: 'Regular', price: item.price ?? 12.5 },
    });
    expect(edited.status(), await edited.text()).toBe(200);
  }

  const before = await products();
  const apply = (headers: Record<string, string>) => request.post(`${url}/apply`, { headers: { ...owner(), ...headers } });
  const applied = await apply(idem('import'));
  expect(applied.status(), await applied.text()).toBe(200);
  expect(await products()).toBe(before + items.length);
  expect([200, 409]).toContain((await apply(idem('import'))).status());
  expect(await products(), 'applying again adds nothing').toBe(before + items.length);

  const other = tenant(`/menu/imports/${await upload()}`);
  expect([200, 204]).toContain((await request.post(`${other}/discard`, { headers: owner() })).status());
  expect((await request.post(`${other}/apply`, { headers: { ...owner(), ...idem('import') } })).status()).toBe(409);
});
