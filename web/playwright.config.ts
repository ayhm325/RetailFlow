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
  // CI shards use isolated SQL Server/Redis instances. Test-level sharding balances
  // large spec files across the three jobs; one worker keeps each shard's data flow
  // sequential. Suites that require ordering can retain an explicit serial mode.
  fullyParallel: true,
  use: {
    baseURL,
    ignoreHTTPSErrors: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
  reporter: [
    ['list'],
    ['html', { open: 'never', outputFolder: 'playwright-report' }],
    ['junit', { outputFile: 'test-results/playwright-junit.xml' }],
  ],
});
