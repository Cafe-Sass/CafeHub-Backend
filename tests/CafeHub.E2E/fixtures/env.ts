const baseUrl = process.env.E2E_BASE_URL ?? 'http://localhost:5089';

if (!/^http:\/\/(localhost|127\.0\.0\.1):5089$/.test(baseUrl)) {
  throw new Error(`Refusing to run: E2E_BASE_URL must be local B (port 5089), got ${baseUrl}`);
}

export type Role = 'owner' | 'manager' | 'captain' | 'cashier' | 'barista' | 'ownerQamar';

export const env = {
  baseUrl,
  slug: 'demo-nagma',
  slug2: 'demo-qamar',
  adminEmail: 'admin-b@local.test',
  emails: {
    owner: 'owner@demo-nagma.test',
    manager: 'manager@demo-nagma.test',
    captain: 'captain@demo-nagma.test',
    cashier: 'cashier@demo-nagma.test',
    barista: 'barista@demo-nagma.test',
    ownerQamar: 'owner@demo-qamar.test',
  } satisfies Record<Role, string>,
};

export function secret(name: 'DEMOPW' | 'ADMINPW'): string {
  const value = process.env[name];
  if (!value) throw new Error(`Environment variable ${name} is not loaded. Use run_e2e.ps1.`);
  return value;
}

export const tenant = (path: string, slug: string = env.slug) => `/t/${slug}/api/v1${path}`;
export const bearer = (token: string) => ({ Authorization: `Bearer ${token}` });
