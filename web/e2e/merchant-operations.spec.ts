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

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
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

          const overflowReport = await page.evaluate(() => {
            const vw = window.innerWidth;
            const diff = document.documentElement.scrollWidth - vw;
            if (diff <= 0) {
              return { diff, offenders: [] as unknown[] };
            }
            const offenders: unknown[] = [];
            for (const el of Array.from(document.querySelectorAll('*'))) {
              const rect = el.getBoundingClientRect();
              if (rect.width === 0 && rect.height === 0) continue;
              if (rect.right > vw + 0.5 || rect.left < -0.5) {
                const cs = getComputedStyle(el);
                const parentRect = el.parentElement?.getBoundingClientRect() ?? null;
                offenders.push({
                  tag: el.tagName,
                  className: typeof el.className === 'string' ? el.className.slice(0, 120) : '',
                  rect: { left: Math.round(rect.left), right: Math.round(rect.right), width: Math.round(rect.width) },
                  parentRect: parentRect
                    ? { left: Math.round(parentRect.left), right: Math.round(parentRect.right), width: Math.round(parentRect.width) }
                    : null,
                  scrollWidth: el.scrollWidth,
                  clientWidth: el.clientWidth,
                  width: cs.width,
                  minWidth: cs.minWidth,
                  display: cs.display,
                  position: cs.position,
                  transform: cs.transform,
                  hidden: cs.display === 'none' || cs.visibility === 'hidden',
                  text: (el.textContent ?? '').trim().slice(0, 80),
                });
                if (offenders.length >= 15) break;
              }
            }
            return { diff, offenders };
          });
          expect(
            overflowReport.diff,
            `Horizontal overflow on ${route.section} (${locale.code}/${locale.dir}) at ${vp.width}x${vp.height}: ${JSON.stringify(overflowReport.offenders)}`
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

test.describe('WP-MD-09 Workspace UX, Mobile Drawer, Unknown-Route & Filter Chips', () => {
  test('mobile drawer opens in RTL, closes on Escape restoring focus, navigates, and unknown route renders empty state', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.focus();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();
    await expect(drawer).toHaveAttribute('dir', 'rtl');

    // Escape closes drawer and restores focus to #mobileSidebarTrigger
    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();

    // Re-open and navigate to Orders via drawer
    await trigger.click();
    await expect(drawer).toBeVisible();
    await drawer.locator(`a[href="/s/${STORE_SLUG}/merchant/orders"]`).click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/orders$`));
    await expect(drawer).toBeHidden();

    // Filter chip interaction & Clear All on Orders
    await page.getByLabel(/تصفية حسب حالة الدفع|Filter by payment status/i).selectOption('1');
    const chipsRegion = page.locator('[data-slot="merchant-filter-chips"]');
    await expect(chipsRegion).toBeVisible();
    await chipsRegion.locator('button').first().click();
    await expect(chipsRegion).toBeHidden();

    // ORD-003: Legacy ?q= query parameter is stripped via replaceState while safe params & hash stay intact
    await page.goto(`/s/${STORE_SLUG}/merchant/orders?q=0791234567&paymentStatus=1#orders-top`, {
      waitUntil: 'domcontentloaded',
    });
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/orders\\?paymentStatus=1#orders-top$`));
    await expect(chipsRegion).toBeVisible();

    // Unknown route shows intentional Section Not Found empty state
    await page.goto(`/s/${STORE_SLUG}/merchant/unknown-route-check`, { waitUntil: 'domcontentloaded' });
    await expect(page.getByText(/الصفحة المطلوبة غير موجودة|Merchant section not found/i)).toBeVisible();
    await page.getByRole('button', { name: /العودة إلى نظرة عامة|Back to Overview/i }).click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/overview$`));

    await monitors.assertClean();
  });
});

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
    }

    await monitors.assertClean();
  });
});


test.describe('WP-MD-10 ORD-014 Server-Side Sorting Runtime Verification', () => {
  test('verifies all 6 sort fields, asc/desc, URL sync, filter combination, Arabic/English labels, and backend 400 validation', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await ensureMerchantSession(page);

    await page.goto(`/s/${STORE_SLUG}/merchant/orders`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

    // Arabic RTL sort controls default to createdAt + desc
    const arSortBy = page.getByLabel('ترتيب الطلبات حسب');
    const arSortDir = page.getByLabel('اتجاه الترتيب');
    await expect(arSortBy).toHaveValue('createdAt');
    await expect(arSortDir).toHaveValue('desc');

    // Switch to English LTR
    await page.locator('#btnLang').click();
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');

    const sortBy = page.getByLabel('Sort orders by');
    const sortDir = page.getByLabel('Sort direction');

    const fields = ['orderNumber', 'total', 'orderStatus', 'fulfillmentStatus', 'paymentStatus', 'createdAt'] as const;
    for (const field of fields) {
      const respPromise = page.waitForResponse(
        res =>
          res.url().includes(`/api/stores/${STORE_SLUG}/merchant/orders?`) &&
          (field === 'createdAt' ? true : res.url().includes(`sortBy=${field}`)) &&
          res.status() === 200
      );
      await sortBy.selectOption(field);
      const res = await respPromise;
      expect(res.status()).toBe(200);
    }

    // Verify sortBy=total + sortDir=asc + active filter paymentStatus=1 syncs URL and resets page=1
    await page.getByLabel('Filter by payment status').selectOption('1');
    const combinedPromise = page.waitForResponse(
      res =>
        res.url().includes(`/api/stores/${STORE_SLUG}/merchant/orders?`) &&
        res.url().includes('paymentStatus=1') &&
        res.url().includes('sortBy=total') &&
        res.url().includes('sortDir=asc') &&
        res.url().includes('page=1') &&
        res.status() === 200
    );
    await sortBy.selectOption('total');
    await sortDir.selectOption('asc');
    await combinedPromise;
    await expect(page).toHaveURL(new RegExp(`paymentStatus=1.*sortBy=total.*sortDir=asc`));

    // Verify backend rejects invalid sortBy & sortDir with 400 ProblemDetails
    const invalidFieldRes = await page.request.get(
      `/api/stores/${STORE_SLUG}/merchant/orders?sortBy=invalidField`
    );
    expect(invalidFieldRes.status()).toBe(400);

    const invalidDirRes = await page.request.get(
      `/api/stores/${STORE_SLUG}/merchant/orders?sortBy=total&sortDir=sideways`
    );
    expect(invalidDirRes.status()).toBe(400);

    await monitors.assertClean();
  });
});

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
    }

    await monitors.assertClean();
  });
});


test.describe('WP-MD-10 ORD-016 Non-Mutating Bulk Selection & Batch Printing Runtime Verification', () => {
  test('verifies desktop & mobile selection, indeterminate state, filter invalidation, batch print, and zero mutations', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await ensureMerchantSession(page);

    const mutatingRequests: string[] = [];
    page.on('request', req => {
      if (
        req.method() === 'POST' &&
        /\/orders\/[^/]+\/(confirm|reject|fulfillment|collect-payment|cancel|delivery)/i.test(req.url())
      ) {
        mutatingRequests.push(req.url());
      }
    });

    // Provide two deterministic orders if store has fewer than 2 so indeterminate + multi-select always exercise live UI
    await page.route(`**/api/stores/${STORE_SLUG}/merchant/orders?*`, async route => {
      const response = await route.fetch();
      const body = await response.json();
      if (!Array.isArray(body.items) || body.items.length < 2) {
        body.items = [
          {
            id: '11111111-1111-1111-1111-111111111101',
            storeId: '00000000-0000-0000-0000-000000000001',
            customerId: '22222222-2222-2222-2222-222222222201',
            orderNumber: 'RF-E2E-1001',
            fulfillmentMode: 1,
            orderStatus: 1,
            fulfillmentStatus: 1,
            paymentStatus: 1,
            currencyCode: 'JOD',
            subtotal: 20,
            deliveryFee: 2,
            total: 22,
            deliveryZoneId: null,
            deliveryZoneName: 'Amman',
            deliveryAddress: 'Abdoun',
            cancellationReason: null,
            createdAtUtc: '2026-12-10T10:00:00Z',
            reservationExpiresAtUtc: '2026-12-10T10:30:00Z',
            items: [
              {
                orderItemId: '33333333-3333-3333-3333-333333333301',
                productId: '44444444-4444-4444-4444-444444444401',
                productName: 'Arabic Coffee Pot',
                sku: 'SKU-COF-01',
                unitPrice: 20,
                quantity: 1,
                lineTotal: 20,
                reservationStatus: 1,
              },
            ],
            reservationSummary: 1,
            version: 'v1',
            fulfillmentAttempts: [],
          },
          {
            id: '11111111-1111-1111-1111-111111111102',
            storeId: '00000000-0000-0000-0000-000000000001',
            customerId: '22222222-2222-2222-2222-222222222202',
            orderNumber: 'RF-E2E-1002',
            fulfillmentMode: 2,
            orderStatus: 2,
            fulfillmentStatus: 2,
            paymentStatus: 1,
            currencyCode: 'JOD',
            subtotal: 30,
            deliveryFee: 0,
            total: 30,
            deliveryZoneId: null,
            deliveryZoneName: null,
            deliveryAddress: null,
            cancellationReason: null,
            createdAtUtc: '2026-12-10T11:00:00Z',
            reservationExpiresAtUtc: '2026-12-10T11:30:00Z',
            items: [
              {
                orderItemId: '33333333-3333-3333-3333-333333333302',
                productId: '44444444-4444-4444-4444-444444444402',
                productName: 'Stoneware Cup',
                sku: 'SKU-CUP-02',
                unitPrice: 15,
                quantity: 2,
                lineTotal: 30,
                reservationStatus: 1,
              },
            ],
            reservationSummary: 1,
            version: 'v1',
            fulfillmentAttempts: [],
          },
        ];
        body.totalCount = 2;
        body.totalPages = 1;
      }
      await route.fulfill({ response, json: body });
    });

    await page.addInitScript(() => {
      (window as unknown as { __rfPrintCalls?: number }).__rfPrintCalls = 0;
      window.print = () => {
        (window as unknown as { __rfPrintCalls: number }).__rfPrintCalls += 1;
      };
    });

    await page.goto(`/s/${STORE_SLUG}/merchant/orders`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);

    const firstRowCheckbox = page.getByRole('checkbox', { name: /Select order RF-/i }).first();
    await expect(firstRowCheckbox).toBeVisible();
    await firstRowCheckbox.check();

    // Header select-all checkbox is indeterminate when 1 of 2 is selected
    const selectAll = page.getByRole('checkbox', { name: 'Select all orders on page' });
    await expect(selectAll).toHaveJSProperty('indeterminate', true);

    // Select all visible -> 2 selected
    await selectAll.check();
    await expect(selectAll).toHaveJSProperty('indeterminate', false);
    const selectionBar = page.getByRole('region', { name: 'Selected orders' });
    await expect(selectionBar).toContainText('2 selected');

    // Open Batch Packing Slips dialog -> verify 2 slips -> Print All invokes window.print() once -> Escape closes
    await selectionBar.getByRole('button', { name: 'Print Packing Slips' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByTestId('packing-slip-sheet')).toHaveCount(2);
    await dialog.getByRole('button', { name: 'Print All' }).click();
    const printCount = await page.evaluate(() => (window as unknown as { __rfPrintCalls: number }).__rfPrintCalls);
    expect(printCount).toBe(1);
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();

    // Filter change invalidates selection
    await page.getByLabel('Filter by payment status').selectOption('1');
    await expect(selectionBar).toBeHidden();

    // Mobile card selection at 390x844
    await page.setViewportSize({ width: 390, height: 844 });
    const mobileCheckbox = page.getByRole('checkbox', { name: /Select order RF-/i }).first();
    await mobileCheckbox.check();
    await expect(page.getByRole('region', { name: 'Selected orders' })).toContainText('1 selected');

    // Non-mutation guarantee: zero confirm/reject/fulfillment/collect-payment requests fired
    expect(mutatingRequests).toEqual([]);

    await monitors.assertClean();
  });
});

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
    }

    await monitors.assertClean();
  });
});


async function ensureEnglish(page: Page) {
  await expect(page.locator('#btnLang')).toBeVisible({ timeout: 10_000 });
  if ((await page.locator('html').getAttribute('dir')) !== 'ltr') {
    await page.locator('#btnLang').click();
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
  }
}

test.describe('WP-MD-10 ORD-015 Saved Order Views Full Lifecycle', () => {
  test('verifies create (excluding q), switch, rename, duplicate, set default, update, reload persistence, and delete', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await ensureMerchantSession(page);

    let capturedCreateBody: Record<string, unknown> | null = null;
    page.on('request', req => {
      if (req.method() === 'POST' && req.url().endsWith('/orders/saved-views')) {
        try {
          capturedCreateBody = req.postDataJSON() as Record<string, unknown>;
        } catch {
          capturedCreateBody = null;
        }
      }
    });

    await page.goto(`/s/${STORE_SLUG}/merchant/orders`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);

    const viewsBar = page.getByRole('region', { name: 'Saved order views' });
    await expect(viewsBar).toBeVisible();

    // Apply structured filter + sort + transient search q
    await page.getByLabel('Filter by order status').selectOption('2');
    await page.getByLabel('Sort orders by').selectOption('total');
    await page.getByLabel('Sort direction').selectOption('asc');
    await page.getByRole('searchbox').fill('0799999999');

    // 1. Save View (must exclude q and page)
    await viewsBar.getByRole('button', { name: 'Save View' }).click();
    const createDialog = page.getByRole('dialog');
    await createDialog.getByLabel('View Name').fill('Confirmed Total Asc');
    await createDialog.getByRole('button', { name: 'Save View' }).click();
    await expect(createDialog).toBeHidden();

    expect(capturedCreateBody).not.toBeNull();
    const def = (capturedCreateBody as { definition?: Record<string, unknown> }).definition ?? {};
    expect(def.orderStatus).toBe(2);
    expect(def.sortBy).toBe('total');
    expect(def.sortDir).toBe('asc');
    expect('q' in def).toBe(false);
    expect('page' in def).toBe(false);

    const viewSelect = viewsBar.getByLabel('Select saved order view');
    await expect(viewSelect).toContainText('Confirmed Total Asc');

    // 2. Switch to Built-in: All Orders and back
    await viewSelect.selectOption('__all__');
    await expect(page.getByLabel('Filter by order status')).toHaveValue('all');
    const createdValue = await viewSelect.locator('option', { hasText: 'Confirmed Total Asc' }).getAttribute('value');
    expect(createdValue).toBeTruthy();
    await viewSelect.selectOption(createdValue!);
    await expect(page.getByLabel('Filter by order status')).toHaveValue('2');
    await expect(page.getByLabel('Sort orders by')).toHaveValue('total');
    await expect(page.getByLabel('Sort direction')).toHaveValue('asc');

    // 3. Rename
    await viewsBar.getByRole('button', { name: 'Rename' }).click();
    const renameDialog = page.getByRole('dialog');
    await renameDialog.getByLabel('New Name').fill('Confirmed Sorted View');
    await renameDialog.getByRole('button', { name: 'Save Name' }).click();
    await expect(renameDialog).toBeHidden();
    await expect(viewSelect).toContainText('Confirmed Sorted View');

    // 4. Duplicate
    await viewsBar.getByRole('button', { name: 'Duplicate' }).click();
    await expect(viewSelect).toContainText('Confirmed Sorted View (Copy)');

    // 5. Update View definition
    await page.getByLabel('Sort direction').selectOption('desc');
    await viewsBar.getByRole('button', { name: 'Update View' }).click();

    // 6. Set Default & verify reload auto-activates default view when URL has no explicit params
    await viewsBar.getByRole('button', { name: 'Set Default' }).click();
    await expect(viewsBar.getByRole('button', { name: 'Clear Default' })).toBeVisible();

    await page.goto(`/s/${STORE_SLUG}/merchant/orders`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    await expect(page.getByLabel('Filter by order status')).toHaveValue('2');
    await expect(page.getByLabel('Sort orders by')).toHaveValue('total');
    await expect(page.getByLabel('Sort direction')).toHaveValue('desc');

    // 7. Delete both created views to leave store clean
    await viewsBar.getByRole('button', { name: 'Delete' }).click();
    let deleteDialog = page.getByRole('dialog');
    await deleteDialog.getByRole('button', { name: 'Delete View' }).click();
    await expect(deleteDialog).toBeHidden();

    const remainingOption = await viewSelect.locator('option', { hasText: 'Confirmed Sorted View' }).getAttribute('value');
    if (remainingOption) {
      await viewSelect.selectOption(remainingOption);
      await viewsBar.getByRole('button', { name: 'Delete' }).click();
      deleteDialog = page.getByRole('dialog');
      await deleteDialog.getByRole('button', { name: 'Delete View' }).click();
      await expect(deleteDialog).toBeHidden();
    }

    await monitors.assertClean();
  });
});

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
    }

    await monitors.assertClean();
  });
});

test.describe('WP-MD-11..WP-INV-01 Full Merchant Operations Runtime Gate', () => {
  test('verifies Notifications bell & inbox, Reports tabs, Product bulk/CSV, Finance, Returns, and Stock Counts', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await ensureMerchantSession(page);

    // 1. Notifications Bell & Full Inbox (WP-MD-11)
    await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);

    const bell = page.getByRole('button', { name: /Notifications/i });
    await expect(bell).toBeVisible();
    await bell.click();
    await expect(page.getByRole('dialog', { name: 'Notification preview' })).toBeVisible();
    await page.getByRole('button', { name: /View all notifications/i }).click();
    await expect(page).toHaveURL(/\/merchant\/notifications/);
    await expect(page.getByText('Notification Center')).toBeVisible();

    // 2. Operational Reports Center (WP-MD-12)
    await page.goto(`/s/${STORE_SLUG}/merchant/reports`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    await expect(
      page.locator('[data-slot="card-description"]', { hasText: /^Confirmed Product Sales$/ })
    ).toBeVisible();
    await expect(page.getByText('Daily Confirmed Product Sales', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Orders' }).click();
    await expect(page.getByText('Confirmed Unpaid COD Exposure')).toBeVisible();
    await page.getByRole('button', { name: 'Inventory' }).click();
    await expect(page.getByText('Inventory Movements Summary')).toBeVisible();

    // 3. Catalog Productivity: Bulk Selection + CSV Export (WP-MD-13)
    await page.goto(`/s/${STORE_SLUG}/merchant/products`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    const firstProductCheckbox = page.getByRole('checkbox', { name: /Select product /i }).first();
    await expect(firstProductCheckbox).toBeVisible();
    await firstProductCheckbox.check();
    await expect(page.getByRole('region', { name: 'Bulk product actions' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Bulk Publish' })).toBeVisible();

    const exportPromise = page.waitForResponse(
      r => r.url().includes('/merchant/products/export') && r.request().method() === 'POST'
    );
    await page.getByRole('button', { name: 'Export CSV' }).click();
    const exportRes = await exportPromise;
    expect(exportRes.status()).toBe(200);

    // 4. Financial Operations & COD Reconciliation (WP-FIN-01)
    await page.goto(`/s/${STORE_SLUG}/merchant/finance`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    await expect(page.getByText('Financial Operations & COD Reconciliation')).toBeVisible();
    await expect(page.getByText('Immutable COD Collection Ledger')).toBeVisible();

    // 5. Customer Returns & Refunds (WP-RET-01)
    await page.goto(`/s/${STORE_SLUG}/merchant/returns`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    await expect(page.getByText('Customer Returns & Refunds')).toBeVisible();

    // 6. Stock Counting & Reconciliation (WP-INV-01)
    await page.goto(`/s/${STORE_SLUG}/merchant/stock-counts`, { waitUntil: 'domcontentloaded' });
    await ensureEnglish(page);
    await expect(page.getByText('Stock Counting & Reconciliation')).toBeVisible();
    await page.getByRole('button', { name: 'Start Stock Count' }).click();
    await expect(page.getByRole('button', { name: 'Submit Counts' })).toBeVisible();
    await page.getByRole('button', { name: 'Submit Counts' }).click();
    await expect(page.getByRole('button', { name: 'Approve & Reconcile' })).toBeVisible();
    await page.getByRole('button', { name: 'Approve & Reconcile' }).click();
    await expect(page.getByText('Completed').first()).toBeVisible();

    await monitors.assertClean();
  });
});

test.describe('WP-MD-CI-01 CSP Nonce & Header Accessible Name Regression', () => {
  test('matches CSP header nonce with meta tag, stamps runtime style elements, and restores scroll on Escape', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await ensureMerchantSession(page);

    const response = await page.goto(`/s/${STORE_SLUG}/merchant/overview`, {
      waitUntil: 'domcontentloaded',
    });
    expect(response).not.toBeNull();

    const cspHeader = response!.headers()['content-security-policy'] ?? '';
    const headerNonceMatch = cspHeader.match(/'nonce-([^']+)'/);
    expect(headerNonceMatch, `Expected style-src nonce in CSP header: ${cspHeader}`).not.toBeNull();
    const headerNonce = headerNonceMatch![1];

    const metaNonce = await page.locator('meta[name="csp-nonce"]').getAttribute('content');
    expect(metaNonce).toBe(headerNonce);

    // Observe newly inserted runtime <style> elements before opening mobile drawer.
    await page.evaluate(() => {
      const inserted: Array<{ nonce: string | null; text: string }> = [];
      (window as unknown as { __rfInsertedStyles: typeof inserted }).__rfInsertedStyles = inserted;
      const observer = new MutationObserver(mutations => {
        for (const m of mutations) {
          for (const node of Array.from(m.addedNodes)) {
            if (node instanceof HTMLStyleElement) {
              inserted.push({
                nonce: node.getAttribute('nonce') || node.nonce || null,
                text: (node.textContent ?? '').slice(0, 80),
              });
            }
          }
        }
      });
      observer.observe(document.documentElement, { childList: true, subtree: true });
      (window as unknown as { __rfStyleObserver: MutationObserver }).__rfStyleObserver = observer;
    });

    const trigger = page.locator('#mobileSidebarTrigger');
    await expect(trigger).toBeVisible();
    await trigger.click();

    const drawer = page.getByRole('dialog');
    await expect(drawer).toBeVisible();

    const insertedStyles = await page.evaluate(() => {
      const w = window as unknown as {
        __rfInsertedStyles: Array<{ nonce: string | null; text: string }>;
        __rfStyleObserver?: MutationObserver;
      };
      w.__rfStyleObserver?.disconnect();
      return w.__rfInsertedStyles;
    });

    for (const styleEl of insertedStyles) {
      expect(
        styleEl.nonce,
        `Runtime <style> element missing matching CSP nonce: ${styleEl.text}`
      ).toBe(headerNonce);
    }

    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    await expect(trigger).toBeFocused();
    await expect(page.locator('body')).not.toHaveAttribute('data-scroll-locked', /.+/);

    await monitors.assertClean();
  });

  test('verifies logout and notification bell accessible names across locales and viewports', async ({
    page,
  }) => {
    const monitors = await attachRuntimeMonitors(page);
    await ensureMerchantSession(page);

    for (const vp of [
      { width: 390, height: 844 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto(`/s/${STORE_SLUG}/merchant/overview`, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('main')).toBeVisible({ timeout: 20_000 });

      for (const locale of ['ar', 'en'] as const) {
        const currentDir = await page.locator('html').getAttribute('dir');
        const expectedDir = locale === 'ar' ? 'rtl' : 'ltr';
        if (currentDir !== expectedDir) {
          await page.locator('#btnLang').click();
        }
        await expect(page.locator('html')).toHaveAttribute('dir', expectedDir);

        const logoutBtn = page.locator('.rf-merchant-topbar__logout');
        await expect(logoutBtn).toBeVisible();
        await expect(logoutBtn).toHaveAccessibleName(locale === 'ar' ? /خروج/ : /Sign out/);

        const bellBtn = page.locator('button[aria-expanded]').filter({
          hasText: locale === 'ar' ? /الإشعارات/ : /Notifications/,
        });
        await expect(bellBtn).toBeVisible();
        const badge = bellBtn.getByTestId('notification-unread-badge');
        if ((await badge.count()) > 0) {
          const badgeText = (await badge.innerText()).trim();
          await expect(bellBtn).toHaveAccessibleName(new RegExp(badgeText.replace('+', '\\+')));
        } else {
          await expect(bellBtn).toHaveAccessibleName(
            locale === 'ar' ? /الإشعارات/ : /Notifications/
          );
        }
      }
    }

    await monitors.assertClean();
  });
});
