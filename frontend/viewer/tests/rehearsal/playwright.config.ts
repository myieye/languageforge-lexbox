import {defineConfig, devices} from '@playwright/test';

export default defineConfig({
  testDir: '.',
  testMatch: '*.test.ts',
  timeout: 100 * 60_000,
  expect: {timeout: 30_000},
  workers: 1,
  retries: 0,
  outputDir: 'test-results',
  reporter: [['github'], ['list']],
  use: {...devices['Desktop Chrome'], ignoreHTTPSErrors: true, actionTimeout: 30_000, navigationTimeout: 60_000},
});
