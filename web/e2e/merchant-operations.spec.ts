import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { computeTotp, getMerchantE2EConfig } from './e2e-env.ts';

const MERCHANT_CONFIG = getMerchantE2EConfig();
const STORE_SLUG = MERCHANT_CONFIG.storeSlug;
const MERCHANT_EMAIL = MERCHANT_CONFIG.email;
const MERCHANT_PASSWORD = MERCHANT_CONFIG.password;
const STORE_B_SLUG = MERCHANT_CONFIG.storeBSlug;

interface CspViolation {
  violatedDirective: string;
  blockedURI: string;
  sourceFile: string;
  lineNumber: number;
  sample: string;
}

async function attachRuntimeMonitors(page: Page) {
  const consoleErrors: string[] = [];
  const pageErrors: string[] = [];

  page.on('console', msg => {
    if (msg.type() === 'error') {
      const text = msg.text();
      // Browser logs a generic resource error for expected 401 (/auth/me anonymous) and 403 (/auth/me tenant-mismatch)
      if (/status of (401|403)\b/.test(text)) {
        return;
      }
      consoleErrors.push(text);
    }
  });
  page.on('pageerror', err => {
    pageErrors.push(err.message);
  });
  await page.addInitScript(() => {
    (window as unknown as { __cspViolations: CspViolation[] }).__cspViolations = [];
    document.addEventListener('securitypolicyviolation', e => {
      (window as unknown as { __cspViolations: CspViolation[] }).__cspViolations.push({
        violatedDirective: e.violatedDirective,
        blockedURI: e.blockedURI,
        sourceFile: e.sourceFile,
        lineNumber: e.lineNumber,
        sample: e.sample,
      });
    });
  });

  return {
    assertClean: async () => {
      const violations = await page.evaluate(
        () => (window as unknown as { __cspViolations: CspViolation[] }).__cspViolations ?? []
      );
      expect(violations, `CSP violations detected: ${JSON.stringify(violations)}`).toEqual([]);
      expect(pageErrors, `Page errors detected: ${pageErrors.join('; ')}`).toEqual([]);
      expect(consoleErrors, `Console errors detected: ${consoleErrors.join('; ')}`).toEqual([]);
    },
  };
}

let enrolledTotpSecret: string | null = null;
let lastTotpStepUsed = -1;

async function nextFreshTotp(secret: string): Promise<string> {
  const currentStep = Math.floor(Date.now() / 1000 / 30);
  const targetStep = currentStep <= lastTotpStepUsed ? lastTotpStepUsed + 1 : currentStep;

  // TotpCryptoHelper.AllowedTimeStepDrift is 1; wait if targetStep would be > currentStep + 1.
  while (Math.floor(Date.now() / 1000 / 30) < targetStep - 1) {
    const nextWindowMs = (targetStep - 1) * 30 * 1000;
    const waitMs = Math.max(100, nextWindowMs - Date.now() + 50);
    await new Promise(resolve => setTimeout(resolve, Math.min(waitMs, 5_000)));
  }

  lastTotpStepUsed = targetStep;
  return computeTotp(secret, targetStep * 30 * 1000);
}

async function loginAsMerchant(page: Page) {
  await page.goto(`/s/${STORE_SLUG}/auth`);
  await page.locator('#loginEmail').fill(MERCHANT_EMAIL);
  await page.locator('#loginPassword').fill(MERCHANT_PASSWORD);
  await page.locator('form button[type="submit"]').first().click();

  const enrollInput = page.locator('#enroll-totp-0');
  const verifyInput = page.locator('#verify-totp-0');
  const dashboardOrStoreUrl = new RegExp(`/s/${STORE_SLUG}(?:/merchant/overview)?/?$`);

  await Promise.race([
    enrollInput.waitFor({ state: 'visible', timeout: 15_000 }),
    verifyInput.waitFor({ state: 'visible', timeout: 15_000 }),
    page.waitForURL(dashboardOrStoreUrl, { timeout: 15_000 }),
  ]);

  if (await enrollInput.isVisible()) {
    const manualKeyLocator = page
      .locator('p')
      .filter({ hasText: /^[a-z2-7]{4}(?:\s+[a-z2-7]{4})+$/i })
      .first();
    await manualKeyLocator.waitFor({ state: 'visible', timeout: 15_000 });
    const manualKeyText = await manualKeyLocator.textContent();
    const cleanedSecret = (manualKeyText ?? '').replace(/\s+/g, '').trim();
    if (!cleanedSecret) {
      throw new Error('Merchant MFA enrollment screen did not render a manual TOTP key.');
    }
    enrolledTotpSecret = cleanedSecret;
    await enrollInput.fill(await nextFreshTotp(cleanedSecret));
    await page.locator('form button[type="submit"]').first().click();

    const ackCheckbox = page.getByRole('checkbox');
    await ackCheckbox.waitFor({ state: 'visible', timeout: 15_000 });
    await ackCheckbox.check();
    await page
      .getByRole('button', { name: /Continue to Merchant Dashboard|المتابعة إلى لوحة التاجر/i })
      .click();
    await page.waitForURL(dashboardOrStoreUrl, { timeout: 15_000 });
    return;
  }

  if (await verifyInput.isVisible()) {
    const secret = enrolledTotpSecret ?? MERCHANT_CONFIG.totpSecret;
    if (!secret) {
      throw new Error(
        'Merchant MFA challenge appeared, but no TOTP secret is available.',
      );
    }
    await verifyInput.fill(await nextFreshTotp(secret));
    await page.locator('form button[type="submit"]').first().click();
    await page.waitForURL(dashboardOrStoreUrl, { timeout: 15_000 });
  }
}

test.describe('Product Host Production Runtime, CSP, Accessibility, and Recovery', () => {
  test.describe.configure({ mode: 'serial' });

  test('serves per-request CSP nonce without unsafe-inline and runs Radix Dialog & Select with 0 CSP violations', async ({
    page,
  }) => {
    test.setTimeout(60_000);
    const monitors = await attachRuntimeMonitors(page);

    const docResponse = await page.goto(`/s/${STORE_SLUG}/merchant/products`);
    expect(docResponse).not.toBeNull();
    const cspHeader = docResponse!.headers()['content-security-policy'] ?? '';
    expect(cspHeader).toContain("default-src 'self'");
    expect(cspHeader).toMatch(/style-src 'self' 'nonce-[A-Za-z0-9+/=]+'/);
    expect(cspHeader).not.toContain('unsafe-inline');

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBeTruthy();
    expect(cspHeader).toContain(`'nonce-${metaNonce}'`);

    await loginAsMerchant(page);
    await page.goto(`/s/${STORE_SLUG}/merchant/categories`);
    await page.getByRole('button', { name: /New Category|تصنيف جديد/i }).waitFor();

    // Open Radix Dialog via keyboard Enter, verify scroll lock + Escape + focus return
    const newCatBtn = page.getByRole('button', { name: /New Category|تصنيف جديد/i });
    await newCatBtn.focus();
    await newCatBtn.press('Enter');

    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await expect(page.locator('body')).toHaveAttribute('data-scroll-locked', '1');

    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);
    await expect(dialog).toHaveCount(0);
    await expect(newCatBtn).toBeFocused();

    // Open Radix Select on Products page, verify Escape + focus return
    await page.goto(`/s/${STORE_SLUG}/merchant/products`);
    const statusTrigger = page.getByRole('combobox').first();
    await statusTrigger.waitFor();
    await statusTrigger.click();
    await expect(page.getByRole('listbox')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('listbox')).toBeHidden();

    await monitors.assertClean();
  });

  test('audits all 5 Merchant Operations sections with axe-core in Arabic RTL and English LTR across viewports', async ({
    page,
  }) => {
    test.setTimeout(60_000);
    const monitors = await attachRuntimeMonitors(page);
    await loginAsMerchant(page);

    const sections = ['overview', 'orders', 'products', 'categories', 'zones', 'settings'] as const;
    const viewports = [
      { width: 1440, height: 900 },
      { width: 1024, height: 768 },
      { width: 768, height: 1024 },
      { width: 390, height: 844 },
      { width: 360, height: 800 },
    ];

    for (const section of sections) {
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto(`/s/${STORE_SLUG}/merchant/${section}`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });
      await expect(page.locator('h1, h2').first()).toBeVisible({ timeout: 20_000 });

      // Arabic RTL axe-core audit
      await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
      const rtlAxe = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
        .analyze();
      expect(
        rtlAxe.violations,
        `RTL axe violations on ${section}: ${JSON.stringify(rtlAxe.violations, null, 2)}`
      ).toEqual([]);

      // Toggle to English LTR and audit again
      await page.locator('#btnLang').click();
      await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
      const ltrAxe = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
        .analyze();
      expect(
        ltrAxe.violations,
        `LTR axe violations on ${section}: ${JSON.stringify(ltrAxe.violations, null, 2)}`
      ).toEqual([]);

      // Switch back to Arabic RTL for next section
      await page.locator('#btnLang').click();

      // Check zero horizontal overflow across all 5 viewports
      for (const vp of viewports) {
        await page.setViewportSize(vp);
        const overflow = await page.evaluate(
          () => document.documentElement.scrollWidth - window.innerWidth
        );
        expect(overflow, `Horizontal overflow on ${section} at ${vp.width}x${vp.height}`).toBeLessThanOrEqual(0);
      }
    }

    // Reduced motion emulation check
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

    await monitors.assertClean();
  });

  test('displays tenant-mismatch recovery banner when navigating from Store A to Store B', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await loginAsMerchant(page);

    await page.goto(`/s/${STORE_B_SLUG}`);
    const banner = page.getByTestId('tenant-mismatch-banner');
    await expect(banner).toBeVisible();

    await monitors.assertClean();
  });

  test('audits public Storefront, Store Auth, and Platform Console with axe-core in RTL & LTR', async ({
    page,
  }) => {
    test.setTimeout(90_000);
    const monitors = await attachRuntimeMonitors(page);
    const publicRoutes = [`/s/${STORE_SLUG}`, `/s/${STORE_SLUG}/auth`, '/platform'] as const;

    for (const routePath of publicRoutes) {
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto(routePath, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });
      if (routePath === `/s/${STORE_SLUG}`) {
        await expect(page.locator('#rf-product-list')).toHaveAttribute('data-catalog-status', 'ready', {
          timeout: 20_000,
        });
      }

      await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
      const rtlAxe = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
        .analyze();
      expect(rtlAxe.violations, `RTL axe violations on ${routePath}`).toEqual([]);

      await page.locator('#btnLang').click();
      await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
      const ltrAxe = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
        .analyze();
      expect(ltrAxe.violations, `LTR axe violations on ${routePath}`).toEqual([]);

      await page.locator('#btnLang').click();

      await page.setViewportSize({ width: 360, height: 800 });
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - window.innerWidth
      );
      expect(overflow, `Horizontal overflow on ${routePath} at 360x800`).toBeLessThanOrEqual(0);
    }

    await monitors.assertClean();
  });
});
