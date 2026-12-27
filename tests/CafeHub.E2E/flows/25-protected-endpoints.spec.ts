import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test, expect } from '../fixtures/test';
import { env } from '../fixtures/env';

test('Flow 25: every staff and admin endpoint refuses a request without a token', async ({ request }) => {
  const spec = JSON.parse(readFileSync(join(__dirname, '..', 'openapi.local.json'), 'utf8').replace(/^\uFEFF/, '')) as { paths: Record<string, object> };
  const open: string[] = [];
  let checked = 0;
  for (const [template, operations] of Object.entries(spec.paths)) {
    if (/\/(guest|auth|connector|onboarding)(\/|$)/.test(template)) continue;
    const url = template.replace('{slug}', env.slug).replace(/\{[^}]+\}/g, '00000000-0000-0000-0000-0000000000aa');
    for (const method of Object.keys(operations)) {
      if (!['get', 'post', 'put', 'delete'].includes(method)) continue;
      const response = await request.fetch(url, { method: method.toUpperCase() });
      await new Promise((done) => setTimeout(done, 220));
      checked++;
      if (response.status() !== 401) open.push(`${method.toUpperCase()} ${template} -> ${response.status()}`);
    }
  }
  console.log(`INFO protected endpoints checked: ${checked}`);
  expect(checked).toBeGreaterThan(100);
  expect(open, 'endpoints that did not answer 401').toEqual([]);
});
