import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';

const STYLES_ROOT = fileURLToPath(new URL('../src/styles/', import.meta.url));
const STYLE_FILES = [
  'base/tokens.css',
  'components/specular.css',
  'retailflow.css',
  'themes/storefront/refresh.css',
  'themes/storefront/storefront-layout.css',
  'themes/storefront/clean-universal-storefront.css',
] as const;

const VIEWPORTS = [
  { width: 360, height: 800 },
  { width: 390, height: 844 },
  { width: 768, height: 1024 },
  { width: 1024, height: 768 },
  { width: 1366, height: 900 },
  { width: 1920, height: 1080 },
] as const;

async function inlineCssImports(filePath: string, seen = new Set<string>()): Promise<string> {
  const resolved = path.resolve(filePath);
  if (seen.has(resolved)) {
    return '';
  }
  seen.add(resolved);

  const raw = await readFile(resolved, 'utf8');
  const dir = path.dirname(resolved);
  const importRegex = /@import\s+["']([^"']+)["']\s*;/g;
  let result = '';
  let lastIndex = 0;

  for (const match of raw.matchAll(importRegex)) {
    const [fullMatch, specifier] = match;
    const matchIndex = match.index ?? 0;
    result += raw.slice(lastIndex, matchIndex);
    lastIndex = matchIndex + fullMatch.length;

    if (specifier.startsWith('.')) {
      result += await inlineCssImports(path.resolve(dir, specifier), seen);
    }
  }

  result += raw.slice(lastIndex);
  return result;
}

async function loadLayoutStyles(): Promise<string> {
  const seen = new Set<string>();
  const styles = await Promise.all(
    STYLE_FILES.map(file => inlineCssImports(path.join(STYLES_ROOT, file), seen)),
  );
  return styles.join('\n');
}

function createFixture(theme: 'standard' | 'storefront'): string {
  const isStorefront = theme === 'storefront';
  const shellClass = isStorefront ? 'rf-app-shell--storefront' : '';
  const headerClass = isStorefront ? 'rf-store-header--storefront' : '';
  const footerClass = isStorefront ? 'rf-store-footer--storefront' : '';
  const pageContent = isStorefront
    ? `
      <div class="rf-storefront-page--storefront">
        <section class="rf-sf-hero" aria-label="Storefront hero">
          <div class="rf-sf-hero__inner">
            <div class="rf-sf-hero__copy">
              <span class="rf-sf-hero__eyebrow">أجهزة ومكوّنات وملحقات</span>
              <h1 class="rf-sf-hero__title">ارتقِ بتجربتك التقنية مع <bdi>Storefront</bdi></h1>
              <p class="rf-sf-hero__description">
                اكتشف أجهزة الكمبيوتر ومكوّناتها وملحقات الألعاب والعمل، واختر ما يناسب استخدامك.
                Explore computers, components, and gaming or work accessories for your setup.
              </p>
              <button class="rf-sf-hero__browse" type="button">تسوّق الآن</button>
            </div>
            <button class="rf-sf-hero__arrow rf-sf-hero__arrow--previous" type="button">السابق</button>
            <button class="rf-sf-hero__arrow rf-sf-hero__arrow--next" type="button">التالي</button>
            <div class="rf-sf-hero__pagination"><button type="button">1</button></div>
          </div>
        </section>
      </div>
    `
    : `
      <div class="rf-storefront-page">
        <section class="rf-customer-page">
          <h1>Storefront</h1>
          <p>Responsive catalog content and normal document flow.</p>
        </section>
      </div>
    `;

  return `
    <div id="root">
      <div class="rf-app-shell ${shellClass}">
        <header class="rf-store-header ${headerClass}">Store header</header>
        <main id="main-content">${pageContent}</main>
        <footer class="rf-store-footer ${footerClass}">Store footer</footer>
        <nav class="rf-mobile-bottom-nav" aria-label="Mobile navigation">
          <a href="#home">Home</a><a href="#shop">Shop</a><a href="#saved">Saved</a>
          <a href="#cart">Cart</a><a href="#account">Account</a>
        </nav>
        <aside class="rf-compare-bar" aria-label="Product comparison">
          <div class="rf-compare-bar__summary"><span class="rf-compare-bar__icon">↔</span><div><strong>Compare products</strong><small>2 selected</small></div></div>
          <div class="rf-compare-bar__items"><span class="rf-compare-chip">Product one</span><span class="rf-compare-chip">Product two</span></div>
          <div class="rf-compare-bar__actions"><button type="button">Compare</button><button type="button">Clear</button></div>
        </aside>
      </div>
    </div>
  `;
}

test.describe('isolated responsive layout contract', () => {
  test('keeps Storefront accents aligned with the current red storefront theme', async () => {
    const css = (await loadLayoutStyles()).toLowerCase();
    const retiredBluePalette = [
      '#0876d1', '#075fa8', '#075fae', '#0864b5', '#0866bb', '#0b72ce',
      '#1689e3', '#1688df', '#1683e1', '#0875c8', '#0c70c7', '#0b68b6',
      '#075ca5', '#126fb4', '#36a5ed', '#70c7f7', '#0b72ce',
      '#086db9', '#7eaed6', '#1d6da9', '#3e8ec2', '#9ec8ef', '#0868bc',
    ];

    for (const color of retiredBluePalette) {
      expect(css, `Retired Storefront accent ${color} must not return`).not.toContain(color);
    }
    expect(css).not.toContain('rgba(8, 118, 209');
    expect(css).not.toContain('rgba(11,114,206');
    expect(css).not.toContain('rgba(11, 114, 206');
    expect(css).not.toContain('rgba(20, 75, 120');
    expect(css).not.toContain('#f0f6fc');
    expect(css).not.toContain('#f0f7ff');
    expect(css).not.toContain('#dcecfb');
  });

  test('keeps standard and Storefront pages dynamic, and separates footer from fixed controls', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });

    for (const theme of ['standard', 'storefront'] as const) {
      await page.locator('body').evaluate((body, fixture) => {
        body.innerHTML = fixture;
      }, createFixture(theme));

      for (const viewport of VIEWPORTS) {
        await page.setViewportSize(viewport);
        await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));

        const initial = await page.evaluate(() => {
          const shell = document.querySelector<HTMLElement>('.rf-app-shell');
          const main = document.querySelector<HTMLElement>('#main-content');
          const hero = document.querySelector<HTMLElement>('.rf-sf-hero');
          const inner = document.querySelector<HTMLElement>('.rf-sf-hero__inner');
          const copy = document.querySelector<HTMLElement>('.rf-sf-hero__copy');
          const footer = document.querySelector<HTMLElement>('.rf-store-footer');
          const nav = document.querySelector<HTMLElement>('.rf-mobile-bottom-nav');
          const tray = document.querySelector<HTMLElement>('.rf-compare-bar');
          if (!shell || !main || !footer || !nav || !tray) return null;

          const rect = (element: HTMLElement) => {
            const box = element.getBoundingClientRect();
            return { top: box.top, right: box.right, bottom: box.bottom, width: box.width, height: box.height };
          };
          return {
            viewportWidth: window.innerWidth,
            documentWidth: document.documentElement.scrollWidth,
            bodyWidth: document.body.scrollWidth,
            shellDisplay: getComputedStyle(shell).display,
            shellDirection: getComputedStyle(shell).flexDirection,
            footerPosition: getComputedStyle(footer).position,
            main: rect(main),
            footer: rect(footer),
            hero: hero ? rect(hero) : null,
            heroScrollHeight: hero?.scrollHeight ?? null,
            inner: inner ? rect(inner) : null,
            innerScrollHeight: inner?.scrollHeight ?? null,
            copy: copy ? rect(copy) : null,
            nav: rect(nav),
            navDisplay: getComputedStyle(nav).display,
            tray: rect(tray),
            trayPosition: getComputedStyle(tray).position,
          };
        });

        const context = `${theme} at ${viewport.width}x${viewport.height}`;
        expect(initial, `Expected layout fixture for ${context}`).not.toBeNull();
        if (!initial) continue;

        expect(initial.documentWidth, `Horizontal document overflow for ${context}`).toBeLessThanOrEqual(viewport.width + 1);
        expect(initial.bodyWidth, `Horizontal body overflow for ${context}`).toBeLessThanOrEqual(viewport.width + 1);
        expect(initial.shellDisplay, `App shell must use flex for ${context}`).toBe('flex');
        expect(initial.shellDirection, `App shell must stack children for ${context}`).toBe('column');
        expect(['fixed', 'absolute'], `Footer must stay in normal flow for ${context}`).not.toContain(initial.footerPosition);
        expect(initial.footer.top, `Footer overlaps main content for ${context}`).toBeGreaterThanOrEqual(initial.main.bottom - 1);
        expect(initial.trayPosition, `Comparison tray should remain floating for ${context}`).toBe('fixed');

        if (initial.hero && initial.inner && initial.copy) {
          expect(initial.hero.right, `Storefront hero exceeds viewport for ${context}`).toBeLessThanOrEqual(viewport.width + 1);
          expect(initial.heroScrollHeight, `Storefront hero content is clipped for ${context}`).toBeLessThanOrEqual(initial.hero.height + 1);
          expect(initial.innerScrollHeight, `Storefront hero inner content is clipped for ${context}`).toBeLessThanOrEqual(initial.inner.height + 1);
          expect(initial.copy.bottom, `Storefront copy escapes its hero for ${context}`).toBeLessThanOrEqual(initial.hero.bottom + 1);
        }

        if (initial.navDisplay !== 'none') {
          expect(initial.tray.bottom, `Comparison tray overlaps mobile navigation for ${context}`).toBeLessThanOrEqual(initial.nav.top + 1);
        }

        await page.evaluate(() => {
          const main = document.querySelector<HTMLElement>('#main-content');
          if (!main) throw new Error('Main content missing from layout fixture');
          const probe = document.createElement('div');
          probe.dataset.dynamicContentProbe = 'true';
          probe.style.cssText = 'display:block;width:100%;height:1200px;min-height:1200px;flex:none;';
          main.append(probe);
          document.documentElement.style.scrollBehavior = 'auto';
          window.scrollTo(0, document.documentElement.scrollHeight);
        });

        const afterGrowth = await page.evaluate(() => {
          const probe = document.querySelector<HTMLElement>('[data-dynamic-content-probe]');
          const footer = document.querySelector<HTMLElement>('.rf-store-footer');
          const tray = document.querySelector<HTMLElement>('.rf-compare-bar');
          const nav = document.querySelector<HTMLElement>('.rf-mobile-bottom-nav');
          if (!probe || !footer || !tray || !nav) return null;
          return {
            probeBottom: probe.getBoundingClientRect().bottom + window.scrollY,
            footerTop: footer.getBoundingClientRect().top + window.scrollY,
            footerBottom: footer.getBoundingClientRect().bottom,
            trayTop: tray.getBoundingClientRect().top,
            trayBottom: tray.getBoundingClientRect().bottom,
            navTop: nav.getBoundingClientRect().top,
            navDisplay: getComputedStyle(nav).display,
            documentWidth: document.documentElement.scrollWidth,
          };
        });

        expect(afterGrowth, `Expected dynamic layout measurements for ${context}`).not.toBeNull();
        if (afterGrowth) {
          expect(afterGrowth.footerTop, `Footer failed to follow expanded content for ${context}`).toBeGreaterThanOrEqual(afterGrowth.probeBottom - 1);
          expect(afterGrowth.footerBottom, `Footer is hidden behind compare tray for ${context}`).toBeLessThanOrEqual(afterGrowth.trayTop + 1);
          if (afterGrowth.navDisplay !== 'none') {
            expect(afterGrowth.trayBottom, `Compare tray is not above mobile nav after growth for ${context}`).toBeLessThanOrEqual(afterGrowth.navTop + 1);
          }
          expect(afterGrowth.documentWidth, `Dynamic content caused horizontal overflow for ${context}`).toBeLessThanOrEqual(viewport.width + 1);
        }

        await page.evaluate(() => document.querySelector('[data-dynamic-content-probe]')?.remove());
      }
    }
  });

  test('lets a long Storefront checkout form determine the grid row height before the footer', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });

    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <div id="root">
          <div class="rf-app-shell rf-app-shell--storefront">
            <header class="rf-store-header rf-store-header--storefront">Store header</header>
            <main id="main-content">
              <div style="display:grid;grid-template-columns:repeat(12,minmax(0,1fr));align-items:start">
                <section class="rf-checkout-panel-shell" style="grid-column:span 5">
                  <div data-long-checkout-form style="min-height:1200px;padding:1rem">
                    <h1>Checkout delivery and payment form</h1>
                    <div style="height:1050px">Long dynamic form fields</div>
                    <button type="button">Confirm order</button>
                  </div>
                </section>
              </div>
            </main>
            <footer class="rf-store-footer rf-store-footer--storefront">Store footer</footer>
          </div>
        </div>
      `;
    });

    for (const viewport of [
      { width: 1024, height: 768 },
      { width: 1366, height: 900 },
      { width: 1920, height: 1080 },
    ]) {
      await page.setViewportSize(viewport);
      await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));

      const metrics = await page.evaluate(() => {
        const panel = document.querySelector<HTMLElement>('.rf-checkout-panel-shell');
        const form = document.querySelector<HTMLElement>('[data-long-checkout-form]');
        const footer = document.querySelector<HTMLElement>('.rf-store-footer');
        if (!panel || !form || !footer) return null;
        return {
          panelHeight: panel.getBoundingClientRect().height,
          formBottom: form.getBoundingClientRect().bottom + window.scrollY,
          footerTop: footer.getBoundingClientRect().top + window.scrollY,
          maxHeight: getComputedStyle(panel).maxHeight,
        };
      });

      expect(metrics, `Expected checkout/footer measurements at ${viewport.width}px`).not.toBeNull();
      if (metrics) {
        expect(metrics.maxHeight, `Checkout panel must not retain a viewport max-height at ${viewport.width}px`).toBe('none');
        expect(metrics.panelHeight, `Checkout panel should expand to its content at ${viewport.width}px`).toBeGreaterThanOrEqual(1199);
        expect(metrics.footerTop, `Footer must follow all checkout form fields at ${viewport.width}px`).toBeGreaterThanOrEqual(metrics.formBottom - 1);
      }
    }
  });


  test('lets a long standard storefront checkout form determine the grid row height before the footer', async ({
    page,
  }) => {
    const css = await loadLayoutStyles();
    await page.setContent(
      '<!doctype html><html lang="ar" dir="rtl"><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>',
    );
    await page.addStyleTag({ content: css });

    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <div id="root">
          <div class="rf-app-shell rf-app-shell--store-customer">
            <header class="rf-store-header">Store header</header>
            <main id="main-content">
              <div class="rf-checkout-page">
                <div style="display:grid;grid-template-columns:repeat(12,minmax(0,1fr));align-items:start">
                  <section class="rf-checkout-panel-shell" style="grid-column:span 5">
                    <div data-long-checkout-form style="min-height:1200px;padding:1rem">
                      <h1>Checkout delivery and payment form</h1>
                      <div style="height:1050px">Long dynamic form fields</div>
                      <button id="placeOrderBtn" type="button" style="height:44px;width:100%">Place Order</button>
                    </div>
                  </section>
                </div>
              </div>
            </main>
            <footer class="rf-store-footer"><div class="rf-footer-grid" style="min-height:240px">Store footer</div></footer>
          </div>
        </div>
      `;
    });

    for (const viewport of [
      { width: 1440, height: 900 },
      { width: 768, height: 1024 },
      { width: 390, height: 844 },
    ]) {
      await page.setViewportSize(viewport);
      await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));

      const btn = page.locator('#placeOrderBtn');
      await btn.scrollIntoViewIfNeeded();

      const metrics = await page.evaluate(() => {
        const panel = document.querySelector<HTMLElement>('.rf-checkout-panel-shell');
        const form = document.querySelector<HTMLElement>('[data-long-checkout-form]');
        const footer = document.querySelector<HTMLElement>('.rf-store-footer');
        const placeOrderBtn = document.querySelector<HTMLElement>('#placeOrderBtn');
        if (!panel || !form || !footer || !placeOrderBtn) return null;

        const cs = getComputedStyle(panel);
        const btnRect = placeOrderBtn.getBoundingClientRect();
        const hitEl = document.elementFromPoint(
          btnRect.left + btnRect.width / 2,
          btnRect.top + btnRect.height / 2,
        );

        return {
          maxHeight: cs.maxHeight,
          overflowY: cs.overflowY,
          panelHeight: panel.getBoundingClientRect().height,
          panelScrollHeight: panel.scrollHeight,
          formBottom: form.getBoundingClientRect().bottom + window.scrollY,
          btnBottom: btnRect.bottom + window.scrollY,
          footerTop: footer.getBoundingClientRect().top + window.scrollY,
          hitIsButton: hitEl === placeOrderBtn || placeOrderBtn.contains(hitEl),
          hitTag: hitEl ? `${hitEl.tagName.toLowerCase()}.${hitEl.className}` : 'null',
        };
      });

      expect(metrics, `Expected standard checkout/footer measurements at ${viewport.width}x${viewport.height}`).not.toBeNull();
      if (metrics) {
        expect(metrics.maxHeight, `Standard checkout panel must not retain a viewport max-height at ${viewport.width}x${viewport.height}`).toBe('none');
        expect(metrics.panelHeight, `Standard checkout panel should expand to its content at ${viewport.width}x${viewport.height}`).toBeGreaterThanOrEqual(1199);
        expect(metrics.footerTop, `Footer must follow all checkout form fields at ${viewport.width}x${viewport.height}`).toBeGreaterThanOrEqual(metrics.formBottom - 1);
        expect(metrics.hitIsButton, `Place Order button must not be intercepted (hit ${metrics.hitTag}) at ${viewport.width}x${viewport.height}`).toBe(true);
      }
    }
  });

  test('keeps the compact circular language toggle visible and keyboard accessible', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html lang="ar" dir="rtl"><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });
    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <header class="rf-store-header rf-store-header--storefront">
          <div class="rf-store-header__actions">
            <button class="rf-language-toggle rf-header-action rf-header-action--language" type="button" aria-label="Switch language to English" aria-pressed="true">AR</button>
          </div>
        </header>
      `;
      const button = body.querySelector<HTMLButtonElement>('.rf-language-toggle');
      button?.addEventListener('click', () => {
        const isAr = button.textContent?.trim() === 'AR';
        button.textContent = isAr ? 'EN' : 'AR';
        button.setAttribute('aria-label', isAr ? 'Switch language to Arabic' : 'Switch language to English');
        button.setAttribute('aria-pressed', String(!isAr));
      });
    });

    for (const width of [360, 390, 768, 1024, 1366]) {
      await page.setViewportSize({ width, height: 800 });
      const metrics = await page.locator('.rf-language-toggle').evaluate(button => {
        const rect = button.getBoundingClientRect();
        return {
          width: rect.width,
          height: rect.height,
          text: button.textContent?.trim(),
          childCount: button.children.length,
          borderRadius: getComputedStyle(button).borderRadius,
          visible: rect.width > 0 && rect.height > 0,
        };
      });
      expect(metrics.visible, `Language control must remain visible at ${width}px`).toBe(true);
      expect(metrics.width, `Language control must be 40px wide at ${width}px`).toBeCloseTo(40, 0);
      expect(metrics.height, `Language control must be 40px tall at ${width}px`).toBeCloseTo(40, 0);
      expect(metrics.borderRadius, `Language control must be circular at ${width}px`).toBe('50%');
      expect(metrics.text, `Only the active language should be visible at ${width}px`).toBe('AR');
      expect(metrics.childCount, `Language control must not include arrows or extra labels at ${width}px`).toBe(0);
    }

    const languageButton = page.getByRole('button', { name: 'Switch language to English' });
    await languageButton.focus();
    await expect(languageButton).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('button', { name: 'Switch language to Arabic' })).toHaveText('EN');
  });

  test('shows visible keyboard focus for Storefront language, sorting, and search controls', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html lang="en"><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });
    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <div class="rf-app-shell rf-app-shell--storefront">
          <header class="rf-store-header rf-store-header--storefront">
            <button class="rf-language-toggle rf-header-action rf-header-action--language" type="button">EN</button>
          </header>
          <label class="rf-commerce-sort">Sort
            <select><option value="newest">Newest</option></select>
          </label>
          <label class="rf-commerce-search-box"><span aria-hidden="true">⌕</span><input type="search" aria-label="Search products" /></label>
          <label class="rf-commerce-filter-search"><span aria-hidden="true">⌕</span><input type="search" aria-label="Filter categories" /></label>
        </div>
      `;
    });

    await page.keyboard.press('Tab');
    const language = page.locator('.rf-language-toggle');
    await expect(language).toBeFocused();
    expect(await language.evaluate(element => getComputedStyle(element).outlineStyle)).not.toBe('none');

    await page.keyboard.press('Tab');
    const sort = page.locator('.rf-commerce-sort select');
    await expect(sort).toBeFocused();
    expect(await sort.evaluate(element => getComputedStyle(element).outlineStyle)).not.toBe('none');

    await page.keyboard.press('Tab');
    const commerceSearch = page.locator('.rf-commerce-search-box');
    await expect(page.getByRole('searchbox', { name: 'Search products' })).toBeFocused();
    const searchFocus = await commerceSearch.evaluate(element => ({
      borderColor: getComputedStyle(element).borderTopColor,
      boxShadow: getComputedStyle(element).boxShadow,
    }));
    expect(searchFocus.borderColor).toBe('rgb(39, 39, 42)');
    expect(searchFocus.boxShadow).not.toBe('none');

    await page.keyboard.press('Tab');
    const filterSearch = page.locator('.rf-commerce-filter-search');
    await expect(page.getByRole('searchbox', { name: 'Filter categories' })).toBeFocused();
    const filterFocus = await filterSearch.evaluate(element => ({
      borderColor: getComputedStyle(element).borderTopColor,
      boxShadow: getComputedStyle(element).boxShadow,
    }));
    expect(filterFocus.borderColor).toBe('rgb(39, 39, 42)');
    expect(filterFocus.boxShadow).not.toBe('none');
  });

  test('keeps Storefront product and category labels readable on light cards', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });
    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <div class="rf-app-shell rf-app-shell--storefront">
          <section class="rf-category-showcase rf-category-showcase--storefront">
            <button class="rf-category-showcase__tile" type="button">
              <span class="rf-category-showcase__name">Graphics Cards</span>
              <span class="rf-category-showcase__subtitle">Graphics Cards</span>
            </button>
          </section>
          <section class="rf-sf-arrivals">
            <article class="rf-sf-arrival-card">
              <button class="rf-sf-arrival-card__name" type="button">GeForce RTX Graphics Card</button>
            </article>
          </section>
        </div>
      `;
    });

    const metrics = await page.evaluate(() => {
      const contrast = (foreground: string, background: string) => {
        const channel = (value: number) => {
          const normalized = value / 255;
          return normalized <= .04045 ? normalized / 12.92 : ((normalized + .055) / 1.055) ** 2.4;
        };
        const rgb = (value: string) => (value.match(/[\d.]+/g) ?? []).slice(0, 3).map(Number);
        const luminance = (value: string) => {
          const [r, g, b] = rgb(value).map(channel);
          return .2126 * r + .7152 * g + .0722 * b;
        };
        const values = [luminance(foreground), luminance(background)].sort((a, b) => b - a);
        return (values[0] + .05) / (values[1] + .05);
      };
      const read = (selector: string, backgroundSelector: string) => {
        const element = document.querySelector<HTMLElement>(selector);
        const background = document.querySelector<HTMLElement>(backgroundSelector);
        if (!element || !background) return null;
        const style = getComputedStyle(element);
        const backgroundColor = getComputedStyle(background).backgroundColor;
        return {
          color: style.color,
          fontSize: Number.parseFloat(style.fontSize),
          contrast: contrast(style.color, backgroundColor),
          text: element.textContent?.trim(),
        };
      };
      return {
        categorySubtitle: read('.rf-category-showcase__subtitle', '.rf-category-showcase__tile'),
        arrivalName: read('.rf-sf-arrival-card__name', '.rf-sf-arrival-card'),
      };
    });

    expect(metrics.categorySubtitle?.text).toBe('Graphics Cards');
    expect(metrics.arrivalName?.text).toBe('GeForce RTX Graphics Card');
    expect(metrics.categorySubtitle?.fontSize ?? 0).toBeGreaterThanOrEqual(10);
    expect(metrics.arrivalName?.fontSize ?? 0).toBeGreaterThanOrEqual(11);
    expect(metrics.categorySubtitle?.contrast ?? 0).toBeGreaterThanOrEqual(4.5);
    expect(metrics.arrivalName?.contrast ?? 0).toBeGreaterThanOrEqual(4.5);
  });

});
