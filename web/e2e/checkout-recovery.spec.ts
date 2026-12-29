import { expect, test } from '@playwright/test';

/**
 * WP-01C — Real browser reload recovery test (route-intercepted simulation).
 *
 * Scope note: This test proves browser-level sessionStorage persistence across
 * a REAL `await page.reload()` (new JavaScript document; old module memory is
 * gone). It uses Playwright route interception to deterministically simulate a
 * lost HTTP response after server commit and is NOT a substitute for SQL Server
 * backend integration tests (`CheckoutIdempotencyExpirationTests`,
 * `CustomerReturnIntegrityAndIdempotencyTests`).
 */
const SLUG = 'storefront';
const USER = {
  userId: '11111111-1111-1111-1111-111111111111',
  storeId: '22222222-2222-2222-2222-222222222222',
  email: 'customer@storefront.test',
  displayName: 'E2E Customer',
  role: 'Customer',
};

const STORE = {
  storeName: 'Storefront',
  storeSlug: SLUG,
  storeType: 1,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: '#8A2432',
  contactEmail: null,
  contactPhone: null,
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: 'Amman, 7th Circle',
};

const NON_EMPTY_CART = {
  storeId: USER.storeId,
  customerId: USER.userId,
  currencyCode: 'JOD',
  subtotal: 10,
  items: [
    {
      productId: 'prod-1',
      productName: 'Espresso Beans',
      sku: 'ESP-1',
      unitPrice: 10,
      quantity: 1,
      lineTotal: 10,
      isAvailable: true,
    },
  ],
  version: 'v1',
};

const EMPTY_CART = {
  ...NON_EMPTY_CART,
  subtotal: 0,
  items: [],
  version: 'v2',
};

const COMMITTED_ORDER = {
  id: 'ord-browser-reload-1',
  storeId: USER.storeId,
  customerId: USER.userId,
  orderNumber: 'ORD-BR-1',
  fulfillmentMode: 1,
  orderStatus: 1,
  fulfillmentStatus: 1,
  paymentStatus: 1,
  currencyCode: 'JOD',
  subtotal: 10,
  deliveryFee: 2,
  total: 12,
  deliveryZoneId: 'z-1',
  deliveryZoneName: 'Abdoun',
  deliveryAddress: 'Rainbow St 99',
  cancellationReason: null,
  createdAtUtc: '2026-12-20T12:00:00Z',
  reservationExpiresAtUtc: '2026-12-20T13:00:00Z',
  items: [],
  reservationSummary: 1,
  version: 'v1',
  fulfillmentAttempts: [],
};

test('WP-01C: recovers pending checkout from browser sessionStorage after real page.reload() with empty cart', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  page.on('console', msg => {
    if (msg.type() === 'error') console.error('[browser console error]', msg.text());
  });
  page.on('pageerror', err => console.error('[browser pageerror]', err.stack || err.message));
  let serverCommitted = false;
  const capturedCheckouts: Array<{ key: string | null; body: unknown }> = [];

  await page.route('**/s/**', async route => {
    if (route.request().resourceType() !== 'document') {
      return route.continue();
    }
    const response = await route.fetch();
    const html = await response.text();
    if (html.includes('name="csp-nonce"')) {
      return route.continue();
    }
    const withNonce = html.replace(
      '</head>',
      '<meta name="csp-nonce" content="e2e-test-nonce" /></head>'
    );
    return route.fulfill({ response, body: withNonce });
  });

  await page.route(`**/api/stores/${SLUG}**`, async route => {
    const req = route.request();
    const url = new URL(req.url());
    const path = url.pathname;

    if (path === `/api/stores/${SLUG}`) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(STORE) });
    }
    if (path === `/api/stores/${SLUG}/auth/me`) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(USER) });
    }
    if (path === `/api/stores/${SLUG}/cart`) {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(serverCommitted ? EMPTY_CART : NON_EMPTY_CART),
      });
    }
    if (path === `/api/stores/${SLUG}/delivery-zones`) {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ zones: [{ id: 'z-1', name: 'Abdoun', flatFee: 2 }] }),
      });
    }
    if (path === `/api/stores/${SLUG}/checkout` && req.method() === 'POST') {
      const headers = req.headers();
      capturedCheckouts.push({
        key: headers['idempotency-key'] ?? null,
        body: req.postDataJSON(),
      });
      if (!serverCommitted) {
        serverCommitted = true;
        return route.abort('failed');
      }
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(COMMITTED_ORDER) });
    }
    if (path === `/api/stores/${SLUG}/orders/${COMMITTED_ORDER.id}`) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(COMMITTED_ORDER) });
    }

    if (path.endsWith('/categories')) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ categories: [] }) });
    }
    if (path.endsWith('/brands')) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ brands: [] }) });
    }
    if (path.endsWith('/saved-products')) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
    }
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ items: [], totalCount: 0 }) });
  });

  await page.goto(`/s/${SLUG}/checkout`);
  await expect(page.getByText('Espresso Beans')).toBeVisible();

  await page.locator('#checkoutCustomerPhone').fill('0794445566');
  await page.locator('#checkoutAddress').fill('Rainbow St 99');
  await page.locator('#checkout-section form button[type="submit"]').click();

  await expect.poll(() => capturedCheckouts.length).toBe(1);
  const firstKey = capturedCheckouts[0].key;
  expect(firstKey).toBeTruthy();

  const storedBeforeReload = await page.evaluate(
    k => window.sessionStorage.getItem(k),
    `retailflow.checkout-operation.v1:${SLUG}:${USER.userId}`
  );
  expect(storedBeforeReload).not.toBeNull();

  // Real browser reload — creates a brand-new JS document; old module memory is gone
  await page.reload();

  // Backend now returns EMPTY cart; recovery card MUST appear instead of empty-cart state
  const recoverBtn = page.getByRole('button', { name: /Retry \/ Recover Order Status|إعادة المحاولة واستعادة الطلب/i });
  await expect(recoverBtn).toBeVisible();

  // Prove no decorative overlay intercepts the recovery button center
  const box = await recoverBtn.boundingBox();
  expect(box).not.toBeNull();
  const hitBelongsToButton = await page.evaluate(
    ({ x, y }) => {
      const target = document.elementFromPoint(x, y);
      return Boolean(target?.closest('button[data-slot="button"]'));
    },
    { x: box!.x + box!.width / 2, y: box!.y + box!.height / 2 }
  );
  expect(hitBelongsToButton).toBe(true);

  await recoverBtn.click();
  await expect(page).toHaveURL(new RegExp(`/s/${SLUG}/orders/${COMMITTED_ORDER.id}\\?confirmed=1`));
  expect(capturedCheckouts).toHaveLength(2);
  expect(capturedCheckouts[1].key).toBe(firstKey);
  expect(capturedCheckouts[1].body).toEqual(capturedCheckouts[0].body);

  const storedAfterRecovery = await page.evaluate(
    k => window.sessionStorage.getItem(k),
    `retailflow.checkout-operation.v1:${SLUG}:${USER.userId}`
  );
  expect(storedAfterRecovery).toBeNull();
});
