import { defineConfig, devices } from '@playwright/test';
import { resolveE2EBaseUrl } from './e2e/e2e-env.ts';

const baseURL = resolveE2EBaseUrl();
const isCi = process.env.CI === 'true';

export default defineConfig({
  testDir: './e2e',
  testMatch: /.*\.spec\.ts$/,
  timeout: 30_000,
  globalTimeout: isCi ? 20 * 60 * 1000 : undefined,
  retries: isCi ? 1 : 0,
  workers: isCi ? 1 : undefined,
  use: {
    baseURL,
    ignoreHTTPSErrors: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      testIgnore: /ui-primitives-phase02a\.spec\.ts$/,
      use: { ...devices['Desktop Chrome'] },
    },
    {
      name: 'dev-harness',
      testMatch: /ui-primitives-phase02a\.spec\.ts$/,
      use: {
        ...devices['Desktop Chrome'],
        baseURL: process.env.PLAYWRIGHT_DEV_BASE_URL ?? 'https://127.0.0.1:5173',
      },
    },
  ],
  reporter: [
    ['list'],
    ['html', { open: 'never', outputFolder: 'playwright-report' }],
    ['junit', { outputFile: 'test-results/playwright-junit.xml' }],
  ],
});
