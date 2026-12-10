import { readFile } from 'node:fs/promises';
import { expect, test } from '@playwright/test';

const STYLE_FILES = [
  'tokens.css',
  'specular.css',
  'retailflow.css',
  'nexacore-refresh.css',
  'nexacore-whiteangel-layout.css',
] as const;

const VIEWPORTS = [
  { width: 360, height: 800 },
  { width: 390, height: 844 },
  { width: 768, height: 1024 },
  { width: 1024, height: 768 },
  { width: 1366, height: 900 },
  { width: 1920, height: 1080 },
] as const;

async function loadLayoutStyles(): Promise<string> {
  const styles = await Promise.all(
    STYLE_FILES.map(file =>
      readFile(new URL(`../src/styles/${file}`, import.meta.url), 'utf8'),
    ),
  );
  return styles.join('\n');
}

function createFixture(theme: 'standard' | 'nexacore'): string {
  const isNexaCore = theme === 'nexacore';
  const shellClass = isNexaCore ? 'rf-app-shell--nexacore' : '';
  const headerClass = isNexaCore ? 'rf-store-header--nexacore' : '';
  const footerClass = isNexaCore ? 'rf-store-footer--nexacore' : '';
  const pageContent = isNexaCore
    ? `
      <div class="rf-storefront-page--nexacore">
        <section class="rf-nexa-hero" aria-label="Storefront hero">
          <div class="rf-nexa-hero__inner">
            <div class="rf-nexa-hero__copy">
              <span class="rf-nexa-hero__eyebrow">أجهزة ومكوّنات وملحقات</span>
              <h1 class="rf-nexa-hero__title">ارتقِ بتجربتك التقنية مع <bdi>NexaCore</bdi></h1>
              <p class="rf-nexa-hero__description">
                اكتشف أجهزة الكمبيوتر ومكوّناتها وملحقات الألعاب والعمل، واختر ما يناسب استخدامك.
                Explore computers, components, and gaming or work accessories for your setup.
              </p>
              <button class="rf-nexa-hero__browse" type="button">تسوّق الآن</button>
            </div>
            <button class="rf-nexa-hero__arrow rf-nexa-hero__arrow--previous" type="button">السابق</button>
            <button class="rf-nexa-hero__arrow rf-nexa-hero__arrow--next" type="button">التالي</button>
            <div class="rf-nexa-hero__pagination"><button type="button">1</button></div>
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
  test('keeps standard and NexaCore pages dynamic, and separates footer from fixed controls', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });

    for (const theme of ['standard', 'nexacore'] as const) {
      await page.locator('body').evaluate((body, fixture) => {
        body.innerHTML = fixture;
      }, createFixture(theme));

      for (const viewport of VIEWPORTS) {
        await page.setViewportSize(viewport);
        await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));

        const initial = await page.evaluate(() => {
          const shell = document.querySelector<HTMLElement>('.rf-app-shell');
          const main = document.querySelector<HTMLElement>('#main-content');
          const hero = document.querySelector<HTMLElement>('.rf-nexa-hero');
          const inner = document.querySelector<HTMLElement>('.rf-nexa-hero__inner');
          const copy = document.querySelector<HTMLElement>('.rf-nexa-hero__copy');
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
          expect(initial.hero.right, `NexaCore hero exceeds viewport for ${context}`).toBeLessThanOrEqual(viewport.width + 1);
          expect(initial.heroScrollHeight, `NexaCore hero content is clipped for ${context}`).toBeLessThanOrEqual(initial.hero.height + 1);
          expect(initial.innerScrollHeight, `NexaCore hero inner content is clipped for ${context}`).toBeLessThanOrEqual(initial.inner.height + 1);
          expect(initial.copy.bottom, `NexaCore copy escapes its hero for ${context}`).toBeLessThanOrEqual(initial.hero.bottom + 1);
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

  test('lets a long NexaCore checkout form determine the grid row height before the footer', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });

    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <div id="root">
          <div class="rf-app-shell rf-app-shell--nexacore">
            <header class="rf-store-header rf-store-header--nexacore">Store header</header>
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
            <footer class="rf-store-footer rf-store-footer--nexacore">Store footer</footer>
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


  test('keeps the NexaCore language switch visible and tappable across desktop and mobile widths', async ({ page }) => {
    const css = await loadLayoutStyles();
    await page.setContent('<!doctype html><html lang="ar" dir="rtl"><head><meta name="viewport" content="width=device-width, initial-scale=1"></head><body></body></html>');
    await page.addStyleTag({ content: css });
    await page.locator('body').evaluate(body => {
      body.innerHTML = `
        <header class="rf-store-header rf-store-header--nexacore">
          <div class="rf-store-header__actions">
            <button class="rf-header-action rf-header-action--language" type="button" aria-label="Switch language to English" aria-pressed="true">
              <span class="rf-language-switch__icon-wrap" aria-hidden="true"><span class="rf-language-switch__icon">◎</span></span>
              <span class="rf-language-switch__current" aria-hidden="true">AR</span>
              <span class="rf-language-switch__swap" aria-hidden="true">↔</span>
              <span class="rf-language-switch__target" aria-hidden="true">EN</span>
            </button>
          </div>
        </header>
      `;
    });

    for (const width of [360, 390, 768, 1024, 1366]) {
      await page.setViewportSize({ width, height: 800 });
      const metrics = await page.locator('.rf-header-action--language').evaluate(button => {
        const rect = button.getBoundingClientRect();
        const current = button.querySelector<HTMLElement>('.rf-language-switch__current');
        const target = button.querySelector<HTMLElement>('.rf-language-switch__target');
        return {
          width: rect.width,
          height: rect.height,
          currentDisplay: current ? getComputedStyle(current).display : 'missing',
          targetDisplay: target ? getComputedStyle(target).display : 'missing',
          visible: rect.width > 0 && rect.height > 0,
        };
      });
      expect(metrics.visible, `Language control must remain visible at ${width}px`).toBe(true);
      expect(metrics.width, `Language control must remain tappable at ${width}px`).toBeGreaterThanOrEqual(width <= 380 ? 58 : 66);
      expect(metrics.height, `Language control must remain tappable at ${width}px`).toBeGreaterThanOrEqual(36);
      expect(metrics.currentDisplay, `Current language must remain visible at ${width}px`).not.toBe('none');
      if (width <= 380) {
        expect(metrics.targetDisplay, `Alternate language hint should collapse on compact screens at ${width}px`).toBe('none');
      } else {
        expect(metrics.targetDisplay, `Alternate language hint should remain visible at ${width}px`).not.toBe('none');
      }
    }
  });

});
