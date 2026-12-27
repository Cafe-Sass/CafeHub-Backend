// This file hits the limits on purpose, so it calls login directly and does not wait out every 429.
import { test, expect } from '../fixtures/test';
import { authPost } from '../fixtures/auth';
import { tenant } from '../fixtures/env';
import { newStaff } from '../fixtures/staff';

test('Flow 26: login rate limit and repeated wrong passwords', async ({ request }) => {
  const staff = await newStaff(request);
  const attempt = (email: string, password: string) => request.post(tenant('/auth/login'), { data: { email, password } });

  const burst: number[] = [];
  for (let i = 0; i < 25; i++) burst.push((await attempt('zz-nobody@demo-nagma.test', 'Zz!wrong-password-1')).status());
  console.log(`INFO rate limit burst: ${burst.join(',')}`);
  expect(burst.filter((s) => s !== 401 && s !== 429)).toEqual([]);
  // 25 attempts cannot fit in two windows of 10, so a 429 must appear if the limit is 10 per minute.
  expect.soft(burst, 'login rate limit on B').toContain(429);

  await new Promise((done) => setTimeout(done, 61_000));
  const wrong: number[] = [];
  for (let i = 0; i < 8; i++) wrong.push((await attempt(staff.email, 'Zz!wrong-password-1')).status());
  const right = await authPost(request, tenant('/auth/login'), { email: staff.email, password: staff.password });
  // The lockout threshold is not known from the documents, so the result is recorded, not judged.
  console.log(`INFO wrong passwords: ${wrong.join(',')} | then the right password: ${right.status()}`);
  expect(wrong.filter((s) => s >= 500)).toEqual([]);
  expect([200, 401, 423]).toContain(right.status());
});
