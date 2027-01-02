import { createHash } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test as base, expect, type BrowserContext, type Page } from '@playwright/test';
import {
  computeTotp,
  E2E_AUTH_STORAGE_PATHS,
  getMerchantE2EConfig,
  getPlatformAdminE2EConfig,
  resolvePortalE2EUrls,
} from './e2e-env.ts';

const lastTotpSteps = new Map<string, number>();

/**
 * Reserves a fresh RFC 6238 TOTP code per role/account using a 0o600 lock file
 * so concurrent workers never reuse the same 30s time step. Never sleeps while holding the lock.
 */
export async function reserveFreshTotpCode(
  totpSecret: string,
  scopeKey: string,
): Promise<string> {
  const runId =
    process.env.E2E_TOTP_RUN_ID ??
    process.env.GITHUB_RUN_ID ??
    String(process.ppid);
  const stepId = createHash('sha256')
    .update(`${runId}:${scopeKey}:${totpSecret}`)
    .digest('hex')
    .slice(0, 20);
  const stateFile = path.join(os.tmpdir(), `rf-e2e-totp-${stepId}.txt`);
  const lockFile = `${stateFile}.lock`;

  while (true) {
    let lockFd: number;
    try {
      lockFd = fs.openSync(lockFile, 'wx', 0o600);
    } catch (error) {
      const code = (error as NodeJS.ErrnoException).code;
      if (code !== 'EEXIST') throw error;

      try {
        const stats = fs.statSync(lockFile);
        if (Date.now() - stats.mtimeMs > 120_000) {
          fs.unlinkSync(lockFile);
        }
      } catch {
        // Released by another worker.
      }
      await new Promise(resolve => setTimeout(resolve, 25));
      continue;
    }

    let waitMs = 0;
    try {
      const currentStep = Math.floor(Date.now() / 30_000);
      let persistedStep = -1;
      try {
        const parsed = Number(fs.readFileSync(stateFile, 'utf8').trim());
        if (Number.isSafeInteger(parsed) && parsed >= 0) persistedStep = parsed;
      } catch {
        // First use in this run.
      }
      const lastUsed = lastTotpSteps.get(stepId) ?? -1;
      const targetStep = Math.max(currentStep, lastUsed + 1, persistedStep + 1);
      if (targetStep <= currentStep + 1) {
        fs.writeFileSync(stateFile, String(targetStep), { encoding: 'utf8', mode: 0o600 });
        lastTotpSteps.set(stepId, targetStep);
        return computeTotp(totpSecret, targetStep * 30_000);
      }
      waitMs = Math.max(50, (targetStep - 1) * 30_000 + 100 - Date.now());
    } finally {
      fs.closeSync(lockFd);
      try {
        fs.unlinkSync(lockFile);
      } catch {
        // Already removed.
      }
    }

    await new Promise(resolve => setTimeout(resolve, waitMs));
  }
}

function ensureAuthDir(filePath: string) {
  fs.mkdirSync(path.dirname(filePath), { recursive: true, mode: 0o700 });
}

/**
 * Signs in through the real Merchant login + TOTP UI flow and saves isolated storage state.
 */
export async function authenticateMerchant(page: Page, saveStorageState = false): Promise<string> {
  const cfg = getMerchantE2EConfig();
  const { merchant } = resolvePortalE2EUrls();
  await page.goto(`${merchant}/s/${encodeURIComponent(cfg.storeSlug)}/auth`);
  await page.getByTestId('login-account-type-team').click();
  await page.locator('input[type="email"]').first().fill(cfg.email);
  await page.locator('input[type="password"]').first().fill(cfg.password);

  const loginRespPromise = page.waitForResponse(
    r => r.url().includes(`/api/stores/${cfg.storeSlug}/merchant/auth/login`) && r.request().method() === 'POST',
  );
  await page.locator('button[type="submit"]').first().click();
  const loginResp = await loginRespPromise;
  expect(loginResp.ok(), `Merchant login failed with HTTP ${loginResp.status()}`).toBe(true);

  const mfaInput = page.locator('#verify-totp-0');
  if (await mfaInput.isVisible({ timeout: 5_000 }).catch(() => false)) {
    const code = await reserveFreshTotpCode(cfg.totpSecret, `merchant:${cfg.storeSlug}:${cfg.email}`);
    await mfaInput.fill(code);
    const verifyRespPromise = page.waitForResponse(
      r => r.url().includes('/auth/mfa/verify') && r.request().method() === 'POST',
    );
    await mfaInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
    const verifyResp = await verifyRespPromise;
    expect(verifyResp.ok(), `Merchant MFA verification failed with HTTP ${verifyResp.status()}`).toBe(true);
  }

  await expect(page).toHaveURL(new RegExp(`/s/${cfg.storeSlug}/merchant`), { timeout: 15_000 });
  if (saveStorageState) {
    const absPath = path.resolve(E2E_AUTH_STORAGE_PATHS.merchant);
    ensureAuthDir(absPath);
    await page.context().storageState({ path: absPath });
  }
  return cfg.storeSlug;
}

/**
 * Signs in through the real Platform Admin login + TOTP UI flow and saves isolated storage state.
 */
export async function authenticatePlatformAdmin(page: Page, saveStorageState = false): Promise<void> {
  const cfg = getPlatformAdminE2EConfig();
  const { platform } = resolvePortalE2EUrls();
  await page.goto(`${platform}/platform/auth`);
  const platformAdminOption = page.getByRole('radio', {
    name: /Platform Admin|أدمن المنصة/i,
  });
  await expect(platformAdminOption).toBeVisible({ timeout: 15_000 });
  await platformAdminOption.click();
  await expect(platformAdminOption).toHaveAttribute('aria-checked', 'true');
  await page.locator('input[type="email"]').first().fill(cfg.email);
  await page.locator('input[type="password"]').first().fill(cfg.password);
  const codeSlotInput = page.locator('input[autocomplete="one-time-code"], input[inputmode="numeric"]').first();
  if (await codeSlotInput.isVisible({ timeout: 2_000 }).catch(() => false)) {
    const code = await reserveFreshTotpCode(cfg.totpSecret, `platform:${cfg.email}`);
    await codeSlotInput.fill(code);
  }

  const loginRespPromise = page.waitForResponse(
    r => r.url().includes('/api/platform/auth/login') && r.request().method() === 'POST',
  );
  await page.locator('button[type="submit"]').first().click();
  const loginResp = await loginRespPromise;
  expect(loginResp.ok(), `Platform Admin login failed with HTTP ${loginResp.status()}`).toBe(true);

  await expect(
    page.getByRole('heading', { name: /^(Platform Dashboard|لوحة قيادة المنصة)$/i }),
  ).toBeVisible({ timeout: 15_000 });
  if (saveStorageState) {
    const absPath = path.resolve(E2E_AUTH_STORAGE_PATHS.platformAdmin);
    ensureAuthDir(absPath);
    await page.context().storageState({ path: absPath });
  }
}

export interface RoleFixtures {
  anonContext: BrowserContext;
  merchantContext: BrowserContext;
  platformAdminContext: BrowserContext;
}

export const test = base.extend<RoleFixtures>({
  anonContext: async ({ browser }, provide) => {
    const context = await browser.newContext();
    try {
      await provide(context);
    } finally {
      await context.close();
    }
  },
  merchantContext: async ({ browser }, provide) => {
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
      await authenticateMerchant(page, false);
      await page.close();
      await provide(context);
    } finally {
      await context.close();
    }
  },
  platformAdminContext: async ({ browser }, provide) => {
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
      await authenticatePlatformAdmin(page, false);
      await page.close();
      await provide(context);
    } finally {
      await context.close();
    }
  },
});

export { expect };
