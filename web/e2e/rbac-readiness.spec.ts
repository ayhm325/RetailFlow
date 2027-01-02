import { expect, test } from '@playwright/test';
import {
  getStoreSlug,
  hasMerchantE2EConfig,
  hasPlatformAdminE2EConfig,
  resolvePortalE2EUrls,
} from './e2e-env.ts';
import {
  authenticateMerchant,
  authenticatePlatformAdmin,
} from './auth-fixtures.ts';

const STORE_SLUG = getStoreSlug();
const PORTAL_URLS = resolvePortalE2EUrls();

test.describe('Phase 03.4.3.1 — Protected Route & RBAC Readiness', () => {
  test('unauthenticated visitor cannot access Merchant Dashboard directly', async ({ page }) => {
    await page.goto(`${PORTAL_URLS.merchant}/s/${encodeURIComponent(STORE_SLUG)}/merchant/overview`);
    await expect(page.locator('[data-slot="merchant-sidebar"], nav[aria-label] table')).toHaveCount(0);
    await expect(page.locator('main, [role="alert"], form').first()).toBeVisible();
  });

  test('unauthenticated visitor cannot access Platform Admin Store Directory directly', async ({ page }) => {
    await page.goto(`${PORTAL_URLS.platform}/platform/stores`);
    await expect(page.getByRole('table', { name: /Store management directory|دليل المتاجر/i })).toHaveCount(0);
    await expect(page.locator('input[type="password"]').first()).toBeVisible();
  });

  test('Merchant can access own dashboard and is blocked from Platform Admin routes', async ({ browser }) => {
    if (!hasMerchantE2EConfig()) {
      if (process.env.CI === 'true') {
        throw new Error(
          'CI failure: Missing E2E_MERCHANT_EMAIL, E2E_MERCHANT_PASSWORD, E2E_STORE_B_SLUG, or E2E_MERCHANT_TOTP_SECRET',
        );
      }
      test.skip(
        true,
        'BLOCKED (local): Missing E2E_MERCHANT_EMAIL, E2E_MERCHANT_PASSWORD, E2E_STORE_B_SLUG, or E2E_MERCHANT_TOTP_SECRET',
      );
    }
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
      const slug = await authenticateMerchant(page, false);
      await page.goto(`/s/${encodeURIComponent(slug)}/merchant/overview`);
      await expect(page).toHaveURL(new RegExp(`/s/${slug}/merchant/overview`));

      // Direct navigation to Platform Admin must NOT expose store directory table
      await page.goto(`${PORTAL_URLS.platform}/platform/stores`);
      await expect(page.getByRole('table', { name: /Store management directory|دليل المتاجر/i })).toHaveCount(0);
    } finally {
      await context.close();
    }
  });

  test('Platform Admin can access authorized administrative routes in isolated context', async ({ browser }) => {
    if (!hasPlatformAdminE2EConfig()) {
      if (process.env.CI === 'true') {
        throw new Error(
          'CI failure: Missing E2E_PLATFORM_ADMIN_EMAIL, E2E_PLATFORM_ADMIN_PASSWORD, or E2E_PLATFORM_ADMIN_TOTP_SECRET',
        );
      }
      test.skip(
        true,
        'BLOCKED (local): Missing E2E_PLATFORM_ADMIN_EMAIL, E2E_PLATFORM_ADMIN_PASSWORD, or E2E_PLATFORM_ADMIN_TOTP_SECRET',
      );
    }
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
      await authenticatePlatformAdmin(page, false);
      await page.goto('/platform/stores');
      await expect(page.getByRole('table', { name: /Store management directory|دليل المتاجر/i })).toBeVisible();
    } finally {
      await context.close();
    }
  });
});
