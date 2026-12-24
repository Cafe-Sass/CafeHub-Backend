import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, type APIRequestContext, type APIResponse } from '@playwright/test';
import { env, secret, tenant, type Role } from './env';

export const tokenFile = join(__dirname, '..', '.auth', 'tokens.json');

export type Session = { accessToken: string; refreshToken: string };

/** Auth endpoints allow 10 requests per minute per IP. A 429 is waited out, never treated as a failure. */
export async function authPost(request: APIRequestContext, url: string, data: object, headers?: Record<string, string>): Promise<APIResponse> {
  let response = await request.post(url, { data, headers });
  for (let attempt = 0; attempt < 2 && response.status() === 429; attempt++) {
    console.log('auth rate limit reached: waiting 61 seconds');
    await new Promise((done) => setTimeout(done, 61_000));
    response = await request.post(url, { data, headers });
  }
  return response;
}

export function loginUrl(role: Role): string {
  return tenant('/auth/login', role === 'ownerQamar' ? env.slug2 : env.slug);
}

export async function login(request: APIRequestContext, role: Role): Promise<Session> {
  const response = await authPost(request, loginUrl(role), { email: env.emails[role], password: secret('DEMOPW') });
  expect(response.status(), `login ${role}`).toBe(200);
  return (await response.json()) as Session;
}

export function token(who: Role | 'admin'): string {
  const all = JSON.parse(readFileSync(tokenFile, 'utf8')) as Record<string, string>;
  if (!all[who]) throw new Error(`No cached token for ${who}`);
  return all[who];
}
