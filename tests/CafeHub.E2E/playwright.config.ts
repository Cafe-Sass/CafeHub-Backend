import { defineConfig } from '@playwright/test';
import { env } from './fixtures/env';

export default defineConfig({
  testDir: '.',
  testMatch: ['api/**/*.spec.ts', 'flows/**/*.spec.ts'],
  globalSetup: './fixtures/global-setup.ts',
  globalTeardown: './fixtures/global-teardown.ts',
  workers: 1,
  fullyParallel: false,
  retries: 0,
  timeout: 200_000,
  reporter: 'list',
  use: {
    baseURL: env.baseUrl,
    trace: 'off',
    extraHTTPHeaders: { Accept: 'application/json' },
  },
});
