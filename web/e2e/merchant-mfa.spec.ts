import { expect, test } from '@playwright/test';
import { resolvePortalE2EUrls } from './e2e-env.ts';

const PORTAL_URLS = resolvePortalE2EUrls();

const STORE_SLUG = 'storefront';
const MERCHANT_USER = {
  userId: '11111111-1111-1111-1111-111111111111',
  storeId: '22222222-2222-2222-2222-222222222222',
  email: 'merchant@storefront.test',
  displayName: 'Storefront Owner',
  role: 'MerchantOwner',
};

test.describe('Merchant MFA End-to-End Flow', () => {
  test('Login -> MFA Enrollment (QR + Manual Key) -> Invalid/Valid TOTP -> Recovery Codes -> Dashboard -> Logout -> Login -> TOTP Verification -> Dashboard', async ({ page }) => {
    let enrolled = false;
    let authenticated = false;
    let pendingChallenge: 'enrollment' | 'verification' | null = null;

    await page.route(`**/api/stores/${STORE_SLUG}**`, async route => {
      const url = route.request().url();
      const method = route.request().method();

      if (url.endsWith(`/api/stores/${STORE_SLUG}`) && method === 'GET') {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            storeName: 'Storefront',
            storeSlug: STORE_SLUG,
            storeType: 1,
            currencyCode: 'JOD',
            logoUrl: null,
            primaryColor: null,
            contactEmail: null,
            contactPhone: null,
            deliveryEnabled: true,
            pickupEnabled: false,
            publicAddress: null,
          }),
        });
        return;
      }

      if (url.endsWith('/auth/me')) {
        if (authenticated) {
          await route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify(MERCHANT_USER),
          });
        } else {
          await route.fulfill({
            status: 401,
            contentType: 'application/problem+json',
            body: JSON.stringify({ status: 401, code: 'AUTHENTICATION_REQUIRED' }),
          });
        }
        return;
      }

      if (url.endsWith('/auth/mfa/challenge')) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            active: pendingChallenge !== null,
            mfaChallengeType: pendingChallenge,
            expiresAtUtc: pendingChallenge ? new Date(Date.now() + 600_000).toISOString() : null,
          }),
        });
        return;
      }

      if (url.endsWith('/auth/login') && method === 'POST') {
        pendingChallenge = enrolled ? 'verification' : 'enrollment';
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            mfaChallengeRequired: true,
            mfaChallengeType: pendingChallenge,
            expiresAtUtc: new Date(Date.now() + 600_000).toISOString(),
          }),
        });
        return;
      }

      if (url.endsWith('/auth/mfa/enroll/setup') && method === 'POST') {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            sharedKey: 'JBSW Y3DP EHPK 3PXP',
            authenticatorUri: 'otpauth://totp/RetailFlow%20(storefront):merchant@storefront.test?secret=JBSWY3DPEHPK3PXP&issuer=RetailFlow%20(storefront)&digits=6',
            expiresAtUtc: new Date(Date.now() + 600_000).toISOString(),
          }),
        });
        return;
      }

      if (url.endsWith('/auth/mfa/enroll/verify') && method === 'POST') {
        const body = route.request().postDataJSON() as { code?: string };
        if (body.code === '000000') {
          await route.fulfill({
            status: 400,
            contentType: 'application/problem+json',
            body: JSON.stringify({ status: 400, code: 'MFA_INVALID_CODE', detail: 'Invalid code' }),
          });
          return;
        }
        enrolled = true;
        pendingChallenge = null;
        authenticated = true;
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            user: MERCHANT_USER,
            recoveryCodes: ['AAAA-1111', 'BBBB-2222', 'CCCC-3333', 'DDDD-4444', 'EEEE-5555'],
          }),
        });
        return;
      }

      if (url.endsWith('/auth/mfa/verify') && method === 'POST') {
        pendingChallenge = null;
        authenticated = true;
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify(MERCHANT_USER),
        });
        return;
      }

      if (url.endsWith('/auth/logout') && method === 'POST') {
        authenticated = false;
        await route.fulfill({ status: 204 });
        return;
      }

      if (url.includes('/catalog/categories')) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({ categories: [] }),
        });
        return;
      }

      if (url.includes('/catalog/brands')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
        return;
      }

      if (url.includes('/merchant/')) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 20 }),
        });
        return;
      }

      await route.fulfill({ status: 200, contentType: 'application/json', body: '{}' });
    });

    await page.goto(`${PORTAL_URLS.merchant}/s/${STORE_SLUG}/auth`);
    await page.locator('#loginEmail').fill(MERCHANT_USER.email);
    await page.locator('#loginPassword').fill('MerchPass!2026');
    await page.locator('form button[type="submit"]').first().click();

    // Flow A: Enrollment screen with QR + manual key
    await expect(page.getByText('JBSW Y3DP EHPK 3PXP')).toBeVisible();
    await page.locator('#enroll-totp-0').fill('000000');
    await page.locator('form button[type="submit"]').click();
    await expect(
      page.getByText(/رمز التحقق غير صحيح|The verification code is incorrect/i)
    ).toBeVisible();

    await page.locator('#enroll-totp-0').fill('123456');
    await page.locator('form button[type="submit"]').click();

    // Recovery codes acknowledgment
    await expect(page.getByText('AAAA-1111')).toBeVisible();
    await page.getByRole('checkbox').check();
    await page.locator('button:not([variant="outline"])').last().click();

    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/overview`));

    // Logout and Flow B: Verification
    await page.locator('.rf-merchant-topbar__logout').click();
    await page.goto(`${PORTAL_URLS.merchant}/s/${STORE_SLUG}/auth`);
    await page.locator('#loginEmail').fill(MERCHANT_USER.email);
    await page.locator('#loginPassword').fill('MerchPass!2026');
    await page.locator('form button[type="submit"]').first().click();

    await page.locator('#verify-totp-0').fill('654321');
    await page.locator('form button[type="submit"]').click();
    await expect(page).toHaveURL(new RegExp(`/s/${STORE_SLUG}/merchant/overview`));
  });
});
