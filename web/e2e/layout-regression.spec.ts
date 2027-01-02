import { expect, test } from '@playwright/test';
import { getStoreSlug, resolvePortalE2EUrls } from './e2e-env.ts';

const STORE_SLUG = getStoreSlug();

const VIEWPORTS = [
  { width: 360, height: 800, name: 'compact-mobile' },
  { width: 390, height: 844, name: 'mobile' },
  { width: 768, height: 1024, name: 'tablet' },
  { width: 1024, height: 768, name: 'small-desktop' },
  { width: 1366, height: 900, name: 'desktop' },
  { width: 1920, height: 1080, name: 'wide-desktop' },
] as const;

const PORTAL_URLS = resolvePortalE2EUrls();

const ROUTES = [
  { name: 'storefront cards', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}`, hasFooter: true },
  { name: 'short information page', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/about`, hasFooter: true },
  { name: 'saved products', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/saved`, hasFooter: true },
  { name: 'cart form', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/cart`, hasFooter: true },
  { name: 'checkout form', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/checkout`, hasFooter: true },
  { name: 'customer orders table', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/orders`, hasFooter: true },
  { name: 'email recovery page', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/confirm-email`, hasFooter: false },
  { name: 'password recovery page', path: `${PORTAL_URLS.storefront}/s/${STORE_SLUG}/reset-password`, hasFooter: false },
  { name: 'merchant dashboard', path: `${PORTAL_URLS.merchant}/s/${STORE_SLUG}/merchant/overview`, hasFooter: false },
] as const;

async function assertResponsiveDocument(page: import('@playwright/test').Page, context: string) {
  const metrics = await page.evaluate(() => ({
    viewportWidth: window.innerWidth,
    documentWidth: document.documentElement.scrollWidth,
    bodyWidth: document.body.scrollWidth,
  }));

  expect(
    metrics.documentWidth,
    `Document horizontal overflow on ${context}: ${metrics.documentWidth}px > ${metrics.viewportWidth}px`,
  ).toBeLessThanOrEqual(metrics.viewportWidth + 1);
  expect(
    metrics.bodyWidth,
    `Body horizontal overflow on ${context}: ${metrics.bodyWidth}px > ${metrics.viewportWidth}px`,
  ).toBeLessThanOrEqual(metrics.viewportWidth + 1);
}

async function assertFooterFlow(page: import('@playwright/test').Page, context: string) {
  const metrics = await page.evaluate(() => {
    const shell = document.querySelector<HTMLElement>('.rf-app-shell');
    const main = document.querySelector<HTMLElement>('#main-content');
    const footer = document.querySelector<HTMLElement>('.rf-store-footer');
    const mobileNav = document.querySelector<HTMLElement>('.rf-mobile-bottom-nav');

    if (!shell || !main || !footer) return null;

    const shellStyle = getComputedStyle(shell);
    const footerStyle = getComputedStyle(footer);
    const shellRect = shell.getBoundingClientRect();
    const mainRect = main.getBoundingClientRect();
    const footerRect = footer.getBoundingClientRect();
    const navStyle = mobileNav ? getComputedStyle(mobileNav) : null;
    const navRect = mobileNav ? mobileNav.getBoundingClientRect() : null;

    return {
      shellDisplay: shellStyle.display,
      shellDirection: shellStyle.flexDirection,
      footerPosition: footerStyle.position,
      shellBottom: shellRect.bottom + window.scrollY,
      mainBottom: mainRect.bottom + window.scrollY,
      footerTop: footerRect.top + window.scrollY,
      footerBottom: footerRect.bottom + window.scrollY,
      footerToShellGap: shellRect.bottom - footerRect.bottom,
      mobileNavVisible: Boolean(navStyle && navStyle.display !== 'none' && navRect && navRect.height > 0),
      mobileNavTop: navRect?.top ?? null,
      footerBottomInViewport: footerRect.bottom,
    };
  });

  expect(metrics, `Expected app shell, main content, and footer on ${context}`).not.toBeNull();
  if (!metrics) return;

  expect(metrics.shellDisplay, `App shell must use flex layout on ${context}`).toBe('flex');
  expect(metrics.shellDirection, `App shell must stack content and footer on ${context}`).toBe('column');
  expect(
    ['fixed', 'absolute'],
    `Footer must remain in normal document flow on ${context}`,
  ).not.toContain(metrics.footerPosition);
  expect(
    metrics.footerTop,
    `Footer overlaps the main content on ${context}`,
  ).toBeGreaterThanOrEqual(metrics.mainBottom - 1);
  expect(
    metrics.footerBottom,
    `Footer is outside the app shell on ${context}`,
  ).toBeLessThanOrEqual(metrics.shellBottom + 1);

  if (metrics.mobileNavVisible && metrics.mobileNavTop !== null) {
    await page.evaluate(() => {
      document.documentElement.style.scrollBehavior = 'auto';
      window.scrollTo(0, document.documentElement.scrollHeight);
    });
    const atDocumentEnd = await page.evaluate(() => {
      const footer = document.querySelector<HTMLElement>('.rf-store-footer');
      const nav = document.querySelector<HTMLElement>('.rf-mobile-bottom-nav');
      if (!footer || !nav) return null;
      return {
        footerBottom: footer.getBoundingClientRect().bottom,
        navTop: nav.getBoundingClientRect().top,
      };
    });
    expect(atDocumentEnd, `Expected footer and mobile navigation on ${context}`).not.toBeNull();
    if (atDocumentEnd) {
      expect(
        atDocumentEnd.footerBottom,
        `Mobile navigation covers the footer on ${context}`,
      ).toBeLessThanOrEqual(atDocumentEnd.navTop + 1);
    }
  }
}

test.describe('Application layout, dynamic page height, footer flow, and responsive sizing', () => {
  test.describe.configure({ mode: 'parallel' });

  for (const route of ROUTES) {
    test(`keeps ${route.name} within responsive layout bounds across viewports`, async ({ page }) => {
      test.setTimeout(60_000);
      await page.emulateMedia({ reducedMotion: 'reduce' });

      await page.setViewportSize({ width: VIEWPORTS[0].width, height: VIEWPORTS[0].height });
      await page.goto(route.path, { waitUntil: 'domcontentloaded' });
      await expect(page.locator('.rf-app-shell')).toBeVisible();

      for (const viewport of VIEWPORTS) {
        await page.setViewportSize({ width: viewport.width, height: viewport.height });
        await page.evaluate(() => void document.documentElement.offsetHeight);

        const context = `${route.name} at ${viewport.name} (${viewport.width}x${viewport.height})`;
        await assertResponsiveDocument(page, context);

        if (route.hasFooter) {
          await expect(page.locator('.rf-store-footer')).toBeVisible();
          await assertFooterFlow(page, context);
        } else {
          await expect(page.locator('.rf-store-footer')).toHaveCount(0);
        }
      }
    });
  }


  test('reserves end-of-page space for the fixed comparison tray', async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize({ width: 360, height: 844 });
    await page.goto(`/s/${STORE_SLUG}`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('#rf-product-list')).toHaveAttribute('data-catalog-status', 'ready', { timeout: 20_000 });
    await expect(page.locator('.rf-store-footer')).toBeVisible();

    // Narrowly scoped CSS contract probe: injects .rf-compare-bar across 6 viewports
    // to verify end-of-page reservation without mutating persisted comparison state.
    await page.evaluate(() => {
      const main = document.querySelector<HTMLElement>('#main-content');
      if (!main) throw new Error('Main content was not rendered');
      const tray = document.createElement('aside');
      tray.className = 'rf-compare-bar';
      tray.textContent = 'Comparison tray layout probe';
      tray.dataset.layoutRegressionProbe = 'comparison-tray';
      main.append(tray);
      document.documentElement.style.scrollBehavior = 'auto';
    });

    for (const width of [360, 390, 768, 1024, 1366, 1920]) {
      await page.setViewportSize({ width, height: 844 });
      await page.evaluate(() => {
        window.scrollTo(0, document.documentElement.scrollHeight);
        void document.documentElement.offsetHeight;
      });

      await expect
        .poll(
          async () =>
            page.evaluate(() => {
              const footer = document.querySelector<HTMLElement>('.rf-store-footer');
              const tray = document.querySelector<HTMLElement>('[data-layout-regression-probe="comparison-tray"]');
              if (!footer || !tray) return null;
              const mobileNav = document.querySelector<HTMLElement>('.rf-mobile-bottom-nav');
              const mobileNavDisplay = mobileNav ? getComputedStyle(mobileNav).display : 'none';
              return {
                footerBottom: footer.getBoundingClientRect().bottom,
                trayTop: tray.getBoundingClientRect().top,
                trayPosition: getComputedStyle(tray).position,
                trayBottom: tray.getBoundingClientRect().bottom,
                mobileNavTop: mobileNav?.getBoundingClientRect().top ?? null,
                mobileNavDisplay,
              };
            }),
          { message: `Waiting for layout metrics at ${width}px`, timeout: 5_000 },
        )
        .not.toBeNull();

      const metrics = await page.evaluate(() => {
        const footer = document.querySelector<HTMLElement>('.rf-store-footer');
        const tray = document.querySelector<HTMLElement>('[data-layout-regression-probe="comparison-tray"]');
        if (!footer || !tray) return null;
        return {
          footerBottom: footer.getBoundingClientRect().bottom,
          trayTop: tray.getBoundingClientRect().top,
          trayPosition: getComputedStyle(tray).position,
          trayBottom: tray.getBoundingClientRect().bottom,
          mobileNavTop: document.querySelector<HTMLElement>('.rf-mobile-bottom-nav')?.getBoundingClientRect().top ?? null,
          mobileNavDisplay: document.querySelector<HTMLElement>('.rf-mobile-bottom-nav')
            ? getComputedStyle(document.querySelector<HTMLElement>('.rf-mobile-bottom-nav')!).display
            : 'none',
        };
      });

      expect(metrics, `Expected footer and comparison tray at ${width}px`).not.toBeNull();
      if (metrics) {
        expect(metrics.trayPosition).toBe('fixed');
        expect(
          metrics.footerBottom,
          `The comparison tray must not cover the footer at ${width}px`,
        ).toBeLessThanOrEqual(metrics.trayTop + 1);
        if (metrics.mobileNavTop !== null && metrics.mobileNavDisplay !== 'none') {
          expect(
            metrics.trayBottom,
            `The comparison tray must stay above mobile navigation at ${width}px`,
          ).toBeLessThanOrEqual(metrics.mobileNavTop + 1);
        }
      }
    }
  });

  test('pushes the footer down when page content grows instead of clipping or overlaying it', async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/s/${STORE_SLUG}/about`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('#main-content')).toBeVisible();
    await expect(page.locator('.rf-store-footer')).toBeVisible();

    const layoutAfterGrowth = await page.evaluate(async () => {
      const main = document.querySelector<HTMLElement>('#main-content');
      const footer = document.querySelector<HTMLElement>('.rf-store-footer');
      if (!main || !footer) return null;

      const baselineDocumentHeight = document.documentElement.scrollHeight;
      const probe = document.createElement('div');
      probe.dataset.layoutRegressionProbe = 'true';
      probe.style.cssText = 'display:block;width:100%;height:1200px;min-height:1200px;flex:none;';
      main.append(probe);
      void document.documentElement.offsetHeight;

      const probeBottom = probe.getBoundingClientRect().bottom + window.scrollY;
      const footerTop = footer.getBoundingClientRect().top + window.scrollY;
      const documentHeight = document.documentElement.scrollHeight;
      probe.remove();
      return { probeBottom, footerTop, baselineDocumentHeight, documentHeight };
    });

    expect(layoutAfterGrowth, 'Expected to measure layout after growing main content').not.toBeNull();
    if (layoutAfterGrowth !== null) {
      expect(
        layoutAfterGrowth.footerTop,
        'Footer should follow the expanded content instead of overlaying it',
      ).toBeGreaterThanOrEqual(layoutAfterGrowth.probeBottom - 1);
      expect(
        layoutAfterGrowth.documentHeight,
        'Document height should grow when main content grows',
      ).toBeGreaterThan(layoutAfterGrowth.baselineDocumentHeight);
    }
  });
});
