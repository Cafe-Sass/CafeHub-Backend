import { test as base, expect, type APIRequestContext, type APIResponse } from '@playwright/test';

export { expect };

/** The API allows 300 requests per minute per IP, so requests are spaced out. */
const gapMs = 220;
let lastAt = 0;

async function pace() {
  const wait = lastAt + gapMs - Date.now();
  if (wait > 0) await new Promise((done) => setTimeout(done, wait));
  lastAt = Date.now();
}

export const test = base.extend({
  request: async ({ request }, use) => {
    const paced = new Proxy(request, {
      get(target, property) {
        const value = Reflect.get(target, property);
        if (typeof value !== 'function') return value;
        if (!['get', 'post', 'put', 'delete'].includes(String(property))) return value.bind(target);
        return async (...args: unknown[]) => {
          await pace();
          const response = await (value as (...a: unknown[]) => Promise<APIResponse>).apply(target, args);
          expect(response.status(), `server error on ${response.url()}`).toBeLessThan(500);
          return response;
        };
      },
    });
    await use(paced as APIRequestContext);
  },
});
