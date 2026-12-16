import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import AxeBuilder from '@axe-core/playwright';
import { expect, test, type BrowserContext, type Page } from '@playwright/test';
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
    await expect(verifyInput).toBeEditable({ timeout: 10_000 });
    await verifyInput.fill(await nextFreshTotp(secret));
    await page.locator('form button[type="submit"]').first().click();

    try {
      await page.waitForURL(dashboardOrStoreUrl, { timeout: 10_000 });
    } catch {
      // If a previous Playwright worker consumed the current 30s TOTP step, wait for the next step and retry once.
      if (await verifyInput.isVisible()) {
        const nextStep = Math.floor(Date.now() / 1000 / 30) + 1;
        const waitMs = Math.max(200, nextStep * 30 * 1000 - Date.now() + 150);
        await new Promise(resolve => setTimeout(resolve, waitMs));
        lastTotpStepUsed = nextStep;
        await verifyInput.fill(computeTotp(secret, nextStep * 30 * 1000));
        await Promise.all([
          page.waitForURL(dashboardOrStoreUrl, { timeout: 20_000 }),
          page.locator('form button[type="submit"]').first().click(),
        ]);
      } else {
        await page.waitForURL(dashboardOrStoreUrl, { timeout: 15_000 });
      }
    }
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

const MERCHANT_MATRIX_ROUTES = [
  { section: 'overview', headingAr: /مرحباً/, headingEn: /Welcome/ },
  { section: 'orders', headingAr: /إدارة الطلبات/, headingEn: /Order Management/ },
  { section: 'products', headingAr: /المنتجات والمخزون/, headingEn: /Products & Inventory/ },
  { section: 'categories', headingAr: /التصنيفات/, headingEn: /Categories/ },
  { section: 'brands', headingAr: /العلامات التجارية/, headingEn: /Brands/ },
  { section: 'inventory-movements', headingAr: /سجل حركات المخزون/, headingEn: /Inventory Movement History/ },
  { section: 'customers', headingAr: /العملاء المسجلون/, headingEn: /Registered Customers/ },
  { section: 'zones', headingAr: /مناطق التوصيل/, headingEn: /Delivery Zones/ },
  { section: 'settings', headingAr: /إعدادات المتجر والتجهيز/, headingEn: /Store Setup & Settings/ },
] as const;

const MERCHANT_MATRIX_LOCALES = [
  { code: 'ar', dir: 'rtl' as const },
  { code: 'en', dir: 'ltr' as const },
] as const;

const MERCHANT_MATRIX_VIEWPORTS = [
  { width: 1440, height: 900 },
  { width: 1024, height: 768 },
  { width: 768, height: 1024 },
  { width: 390, height: 844 },
  { width: 360, height: 800 },
] as const;

const SESSION_CACHE_FILE = path.join(os.tmpdir(), 'rf-e2e-merchant-cookies.json');
let cachedMerchantCookies: Awaited<ReturnType<BrowserContext['cookies']>> | null = null;

async function ensureMerchantSession(page: Page) {
  if (!cachedMerchantCookies && fs.existsSync(SESSION_CACHE_FILE)) {
    try {
      const parsed = JSON.parse(fs.readFileSync(SESSION_CACHE_FILE, 'utf8'));
      if (Array.isArray(parsed) && parsed.length > 0) {
        cachedMerchantCookies = parsed;
      }
    } catch {
      // Ignore stale cache and perform fresh login
    }
  }
  if (cachedMerchantCookies) {
    await page.context().addCookies(cachedMerchantCookies);
    return;
  }
  await loginAsMerchant(page);
  cachedMerchantCookies = await page.context().cookies();
  try {
    fs.writeFileSync(SESSION_CACHE_FILE, JSON.stringify(cachedMerchantCookies), 'utf8');
  } catch {
    // Non-fatal in read-only temp dirs
  }
}

test.describe('Merchant Dashboard 9-Route x 2-Locale x 5-Viewport Matrix (90 cases)', () => {
  test.describe.configure({ mode: 'parallel' });
  for (const route of MERCHANT_MATRIX_ROUTES) {
    for (const locale of MERCHANT_MATRIX_LOCALES) {
      for (const vp of MERCHANT_MATRIX_VIEWPORTS) {
        test(`route=${route.section} | locale=${locale.code} | dir=${locale.dir} | viewport=${vp.width}x${vp.height}`, async ({
          page,
        }) => {
          const monitors = await attachRuntimeMonitors(page);
          await page.emulateMedia({ reducedMotion: 'reduce' });
          await page.setViewportSize({ width: vp.width, height: vp.height });
          await ensureMerchantSession(page);

          await page.goto(`/s/${STORE_SLUG}/merchant/${route.section}`, { waitUntil: 'domcontentloaded' });
          await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/${route.section}(?:\\?.*)?$`));
          await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

          const currentDir = await page.locator('html').getAttribute('dir');
          if (currentDir !== locale.dir) {
            await page.locator('#btnLang').click();
          }
          await expect(page.locator('html')).toHaveAttribute('dir', locale.dir);

          const expectedHeading = locale.code === 'ar' ? route.headingAr : route.headingEn;
          await expect(page.locator('h1').first()).toContainText(expectedHeading, { timeout: 20_000 });

          const overflow = await page.evaluate(
            () => document.documentElement.scrollWidth - window.innerWidth
          );
          expect(
            overflow,
            `Horizontal overflow on ${route.section} (${locale.code}/${locale.dir}) at ${vp.width}x${vp.height}`
          ).toBeLessThanOrEqual(0);

          const axeResult = await new AxeBuilder({ page })
            .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
            .analyze();
          expect(
            axeResult.violations,
            `Axe violations on ${route.section} (${locale.code}/${locale.dir}) at ${vp.width}x${vp.height}: ${JSON.stringify(axeResult.violations, null, 2)}`
          ).toEqual([]);

          await page.keyboard.press('Tab');
          const afterTabTag = await page.evaluate(() => document.activeElement?.tagName ?? 'NONE');
          expect(afterTabTag).not.toBe('BODY');
          await page.keyboard.press('Shift+Tab');

          await monitors.assertClean();
        });
      }
    }
  }
});
