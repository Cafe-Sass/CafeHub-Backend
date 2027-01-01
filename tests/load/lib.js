import { Counter, Rate } from 'k6/metrics';

export const rateLimited = new Counter('rate_limited_429');
export const serverErrors = new Counter('server_errors_5xx');
export const successRate = new Rate('success_rate');

export function env(name, fallback) {
  const value = __ENV[name];
  if (value === undefined || value === '') {
    if (fallback !== undefined) return fallback;
    throw new Error(`Missing required env var: ${name}`);
  }
  return value;
}

export function baseUrl() {
  let url = env('BASE_URL', 'http://localhost:5000');
  while (url.endsWith('/')) url = url.slice(0, -1);
  const host = url.replace(/^https?:\/\//, '').split(/[/:]/)[0].toLowerCase();
  const allowed =
    host === 'localhost' ||
    host === '127.0.0.1' ||
    host === '::1' ||
    host.endsWith('.local') ||
    host.includes('staging');
  if (!allowed) {
    throw new Error(
      `Refusing to run load tests against "${host}". ` +
        'Only localhost or a host containing "staging" is allowed. ' +
        'Never point BASE_URL at production.'
    );
  }
  return url;
}

export function tenantSlug() {
  return env('TENANT_SLUG');
}

export function record(res, expectedStatuses) {
  if (res.status === 429) rateLimited.add(1);
  if (res.status >= 500) serverErrors.add(1);
  successRate.add(expectedStatuses.includes(res.status));
  return expectedStatuses.includes(res.status);
}

export function rampStages() {
  const peak = Number(env('PEAK_VUS', '10'));
  return [
    { duration: env('RAMP_UP', '30s'), target: peak },
    { duration: env('STEADY', '1m'), target: peak },
    { duration: env('RAMP_DOWN', '15s'), target: 0 },
  ];
}

export function thresholds(p95Ms) {
  return {
    http_req_duration: [`p(95)<${Number(env('P95_MS', String(p95Ms)))}`],
    success_rate: ['rate>0.99'],
    server_errors_5xx: ['count==0'],
  };
}

export function uniqueId(prefix) {
  return `${prefix}-${__VU}-${__ITER}-${Date.now()}-${Math.floor(Math.random() * 1e9)}`;
}
