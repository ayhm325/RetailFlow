import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { getCustomerE2EConfig, getStoreSlug, resolvePortalE2EUrls } from './e2e-env.ts';

const STORE_SLUG = getStoreSlug();
const PORTAL_URLS = resolvePortalE2EUrls();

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
    async assertClean() {
      const cspViolations = await page.evaluate(
        () => (window as unknown as { __cspViolations?: CspViolation[] }).__cspViolations ?? [],
      );
      expect(consoleErrors, 'Expected zero console errors').toEqual([]);
      expect(pageErrors, 'Expected zero uncaught page errors').toEqual([]);
      expect(cspViolations, 'Expected zero CSP violations').toEqual([]);
    },
  };
}

async function assertAxeClean(page: Page, contextLabel: string) {
  const startedAt = Date.now();
  const domCount = await page.evaluate(() => document.querySelectorAll('*').length);
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    .analyze();
  const durationMs = Date.now() - startedAt;
  console.info(`[a11y] ${contextLabel}: ${durationMs}ms (${domCount} DOM nodes, ${results.violations.length} violations)`);
  expect(
    results.violations,
    `Axe accessibility violations on ${contextLabel}: ${JSON.stringify(results.violations, null, 2)}`,
  ).toEqual([]);
}

async function assertNoHorizontalOverflow(page: Page, contextLabel: string) {
  const overflow = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(
    overflow.scrollWidth,
    `Horizontal overflow detected on ${contextLabel}: scrollWidth=${overflow.scrollWidth} > innerWidth=${overflow.innerWidth}`,
  ).toBeLessThanOrEqual(overflow.innerWidth + 1);
}

const STOREFRONT_A11Y_VIEWPORTS = [
  { name: 'desktop', width: 1440, height: 900 },
  { name: 'tablet', width: 768, height: 1024 },
  { name: 'mobile', width: 390, height: 844 },
] as const;

test.describe('Storefront & Platform Accessibility Gates', () => {
  test.describe.configure({ mode: 'parallel' });

  for (const vp of STOREFRONT_A11Y_VIEWPORTS) {
    test(`passes axe-core and overflow checks on Storefront (${vp.name}) in RTL & LTR`, async ({ page }) => {
      test.setTimeout(90_000);
      await page.emulateMedia({ reducedMotion: 'reduce' });
      const monitors = await attachRuntimeMonitors(page);

      await page.setViewportSize({ width: vp.width, height: vp.height });
      await page.goto(`/s/${STORE_SLUG}`);
      await expect(page.locator('main')).toBeVisible();

      // Arabic RTL
      await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
      await assertNoHorizontalOverflow(page, `storefront-${vp.name}-ar`);
      await assertAxeClean(page, `storefront-${vp.name}-ar`);

      // Switch to English LTR
      await page.locator('#btnLang').click();
      await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
      await assertNoHorizontalOverflow(page, `storefront-${vp.name}-en`);
      await assertAxeClean(page, `storefront-${vp.name}-en`);

      // Restore Arabic preference
      await page.locator('#btnLang').click();
      await monitors.assertClean();
    });
  }

  test('passes axe-core and overflow checks on Store Auth page', async ({ page }) => {
    test.setTimeout(60_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/s/${STORE_SLUG}/auth`);
    await assertNoHorizontalOverflow(page, 'store-auth-desktop-ar');
    await assertAxeClean(page, 'store-auth-desktop-ar');
    await monitors.assertClean();
  });

  test('passes axe-core and overflow checks on Platform Console in Desktop & Mobile', async ({ page }) => {
    test.setTimeout(60_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`${PORTAL_URLS.platform}/platform`);
    await assertNoHorizontalOverflow(page, 'platform-desktop-ar');
    await assertAxeClean(page, 'platform-desktop-ar');

    await page.setViewportSize({ width: 390, height: 844 });
    await assertNoHorizontalOverflow(page, 'platform-mobile-ar');
    await assertAxeClean(page, 'platform-mobile-ar');

    await monitors.assertClean();
  });
});

test.describe('Customer Journey, Language Persistence & Authenticated Accessibility Gates', () => {
  test('persists language preference across reloads and toggles RTL/LTR cleanly', async ({ page }) => {
    test.setTimeout(60_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/s/${STORE_SLUG}`);

    const langButton = page.locator('#btnLang');
    await expect(langButton).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'ar');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

    await langButton.click();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');

    const storedLang = await page.evaluate(() => window.localStorage.getItem('retailflow.lang'));
    expect(storedLang).toBe('en');

    await page.reload();
    await expect(langButton).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');

    await langButton.click();
    await expect(page.locator('html')).toHaveAttribute('lang', 'ar');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

    await monitors.assertClean();
  });

  test('supports keyboard-only dialog open/Escape focus-return and catalog sort on Storefront', async ({ page }) => {
    test.setTimeout(60_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/s/${STORE_SLUG}`);
    await expect(page.locator('#rf-product-list')).toHaveAttribute('data-catalog-status', 'ready', { timeout: 20_000 });

    const quickViewBtn = page.getByRole('button', { name: /عرض سريع|Quick view/i }).first();
    await expect(quickViewBtn).toBeVisible();
    await quickViewBtn.focus();
    await page.keyboard.press('Enter');

    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await assertAxeClean(page, 'storefront-product-dialog');

    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(quickViewBtn).toBeFocused();

    // Sort select interaction
    const sortSelect = page.locator('select').last();
    if (await sortSelect.isVisible()) {
      await sortSelect.selectOption('name_desc');
    }

    await monitors.assertClean();
  });

  test('completes Customer Auth -> Cart -> COD Checkout -> Confirmation -> Orders -> Detail', async ({
    page,
  }) => {
    test.setTimeout(120_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });

    const customer = getCustomerE2EConfig();

    // 1. Store Auth
    await page.goto(`/s/${STORE_SLUG}/auth`);
    await assertNoHorizontalOverflow(page, 'store-auth-desktop-ar');

    await page.locator('#loginEmail').fill(customer.email);
    await page.locator('#loginPassword').fill(customer.password);
    await page.locator('form button[type="submit"]').first().click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/?$`));

    // 2. Wait for explicit catalog readiness, then add first product to cart
    await expect(page.locator('#rf-product-list')).toHaveAttribute('data-catalog-status', 'ready', { timeout: 20_000 });
    const addButton = page.getByRole('button', { name: /أضف للسلة|Add to cart/i }).first();
    await expect(addButton).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        r =>
          ((r.url().includes('/cart/items/add') && r.request().method() === 'POST') ||
            (r.url().includes('/cart/items') && r.request().method() === 'PUT')) &&
          r.ok(),
      ),
      addButton.click(),
    ]);

    // 3. Cart & COD Checkout
    await page.getByRole('link', { name: /السلة|Cart/i }).click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/cart$`));
    await expect(page.getByText('Cedar Craft Mug', { exact: true }).first()).toBeVisible({ timeout: 20_000 });
    const proceedToCheckout = page.getByRole('button', { name: /الانتقال لإتمام الطلب|Proceed to Checkout/i });
    await expect(proceedToCheckout).toBeEnabled({ timeout: 20_000 });
    await proceedToCheckout.click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/checkout$`));
    // Checkout rehydrates the authenticated cart and delivery zones after the route transition.
    // Wait for the async cart + zones load rather than using Playwright's 5s default.
    await expect(page.locator('#checkoutAddress')).toBeVisible({ timeout: 20_000 });
    await assertNoHorizontalOverflow(page, 'cart-checkout-desktop-ar');

    const zoneTrigger = page.locator('#checkoutZone');
    if (await zoneTrigger.isVisible()) {
      await zoneTrigger.click();
      const firstZoneOption = page.getByRole('option').first();
      if (await firstZoneOption.isVisible()) {
        await firstZoneOption.click();
      }
    }

    await page.locator('#checkoutCustomerPhone').fill('+962790000001');
    await page.locator('#checkoutAddress').fill('Abdoun, Street 14, Building 7');
    const placeOrderButton = page.getByRole('button', { name: /تأكيد الطلب|Place Order/i });
    await placeOrderButton.scrollIntoViewIfNeeded();
    const checkoutOverlap = await page.evaluate(() => {
      const btn = Array.from(document.querySelectorAll('button')).find(el =>
        /تأكيد الطلب|Place Order/i.test(el.textContent ?? ''),
      );
      const footer = document.querySelector<HTMLElement>('.rf-store-footer');
      if (!btn || !footer) return null;
      const btnRect = btn.getBoundingClientRect();
      const footerRect = footer.getBoundingClientRect();
      return {
        btnBottom: btnRect.bottom + window.scrollY,
        footerTop: footerRect.top + window.scrollY,
      };
    });
    expect(checkoutOverlap).not.toBeNull();
    if (checkoutOverlap) {
      expect(checkoutOverlap.btnBottom).toBeLessThanOrEqual(checkoutOverlap.footerTop + 1);
    }
    await placeOrderButton.click();

    // 4. Order Confirmation (?confirmed=1)
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/orders/[^/]+\\?confirmed=1$`));
    await assertNoHorizontalOverflow(page, 'order-confirmation-desktop-ar');

    await page.reload();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/orders/[^/]+\\?confirmed=1$`));

    // 5. Customer Orders list
    await page.goto(`/s/${STORE_SLUG}/orders`);
    await expect(page.locator('main')).toBeVisible();
    await assertNoHorizontalOverflow(page, 'customer-orders-desktop-ar');

    // 6. Customer Order Details
    const detailBtn = page.getByRole('button', { name: /التفاصيل|Details/i }).first();
    await expect(detailBtn).toBeVisible();
    await detailBtn.click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/orders/[^/?]+$`));
    await assertNoHorizontalOverflow(page, 'customer-order-detail-desktop-ar');

    await monitors.assertClean();
  });

  test('passes axe-core checks on authenticated Checkout, Orders, and Order Details', async ({ page }) => {
    test.setTimeout(150_000);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const monitors = await attachRuntimeMonitors(page);
    await page.setViewportSize({ width: 1440, height: 900 });

    const customer = getCustomerE2EConfig();

    await page.goto(`/s/${STORE_SLUG}/auth`);
    await page.locator('#loginEmail').fill(customer.email);
    await page.locator('#loginPassword').fill(customer.password);
    await page.locator('form button[type="submit"]').first().click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/?$`));

    // Add item so Checkout renders full form
    await expect(page.locator('#rf-product-list')).toHaveAttribute('data-catalog-status', 'ready', { timeout: 20_000 });
    const addButton = page.getByRole('button', { name: /أضف للسلة|Add to cart/i }).first();
    await Promise.all([
      page.waitForResponse(
        r =>
          ((r.url().includes('/cart/items/add') && r.request().method() === 'POST') ||
            (r.url().includes('/cart/items') && r.request().method() === 'PUT')) &&
          r.ok(),
      ),
      addButton.click(),
    ]);

    await page.goto(`/s/${STORE_SLUG}/checkout`);
    await expect(page.locator('#checkoutAddress')).toBeVisible({ timeout: 20_000 });
    await assertAxeClean(page, 'cart-checkout-desktop-ar');

    await page.goto(`/s/${STORE_SLUG}/orders`);
    await expect(page.locator('main')).toBeVisible();
    await assertAxeClean(page, 'customer-orders-desktop-ar');

    const detailBtn = page.getByRole('button', { name: /التفاصيل|Details/i }).first();
    if (await detailBtn.isVisible()) {
      await detailBtn.click();
      await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/orders/[^/?]+$`));
      await assertAxeClean(page, 'customer-order-detail-desktop-ar');
    }

    await monitors.assertClean();
  });
});
