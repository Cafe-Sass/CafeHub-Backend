import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname } from 'node:path';
import { expect, request as playwrightRequest } from '@playwright/test';
import { bearer, env, secret, tenant, type Role } from './env';
import { authPost, login, tokenFile } from './auth';

export default async function globalSetup() {
  const request = await playwrightRequest.newContext({ baseURL: env.baseUrl });
  try {
    const tokens: Record<string, string> = {};
    for (const role of Object.keys(env.emails) as Role[]) {
      tokens[role] = (await login(request, role)).accessToken;
    }
    const admin = await authPost(request, '/api/v1/admin/auth/login', { email: env.adminEmail, password: secret('ADMINPW') });
    expect(admin.status(), 'login admin').toBe(200);
    tokens.admin = ((await admin.json()) as { accessToken: string }).accessToken;

    for (const [path, expected] of [['/branches', 2], ['/menu/products', 25]] as const) {
      const response = await request.get(tenant(`${path}?PageSize=1&IncludeTotalCount=true`), { headers: bearer(tokens.owner) });
      expect(response.status(), `PRECHECK ${path}`).toBe(200);
      const total = Number(((await response.json()) as { totalCount: number }).totalCount);
      expect(total, `Database is NOT golden: ${path}`).toBe(expected);
    }

    mkdirSync(dirname(tokenFile), { recursive: true });
    writeFileSync(tokenFile, JSON.stringify(tokens));
  } finally {
    await request.dispose();
  }
}
