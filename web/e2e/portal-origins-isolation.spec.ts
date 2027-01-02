import { request as playwrightRequest } from '@playwright/test';
import { expect, test, reserveFreshTotpCode } from './auth-fixtures.ts';
import {
  getCompanyE2EConfig,
  getCustomerE2EConfig,
  getMerchantE2EConfig,
  resolvePortalE2EUrls,
} from './e2e-env.ts';

function hasDistinctPortalOrigins(urls: ReturnType<typeof resolvePortalE2EUrls>): boolean {
  return new Set([urls.platform, urls.company, urls.merchant, urls.storefront]).size === 4;
}

test.describe('OD-PORTAL-02 Multi-Origin Session Isolation', () => {
  test('Customer and Merchant remain simultaneously signed in across distinct portal origins in one BrowserContext and log out independently', async ({
    anonContext,
  }) => {
    const portalUrls = resolvePortalE2EUrls();
    test.skip(
      !hasDistinctPortalOrigins(portalUrls),
      'Requires 4 distinct portal origins (configured in CI via PLAYWRIGHT_{PLATFORM,COMPANY,MERCHANT,STOREFRONT}_URL).',
    );

    const storefrontOrigin = portalUrls.storefront;
    const merchantOrigin = portalUrls.merchant;
    const customerCfg = getCustomerE2EConfig();
    const merchantCfg = getMerchantE2EConfig();

    const storefrontPage = await anonContext.newPage();
    const merchantPage = await anonContext.newPage();

    try {
      // 1. Sign in as Customer on storefrontOrigin.
      await storefrontPage.goto(`${storefrontOrigin}/s/${encodeURIComponent(customerCfg.storeSlug)}/auth`);
      await storefrontPage.locator('input[type="email"]').first().fill(customerCfg.email);
      await storefrontPage.locator('input[type="password"]').first().fill(customerCfg.password);

      const custLoginPromise = storefrontPage.waitForResponse(
        r => r.url().includes(`/api/stores/${customerCfg.storeSlug}/auth/login`) && r.request().method() === 'POST',
      );
      await storefrontPage.locator('button[type="submit"]').first().click();
      const custLoginResp = await custLoginPromise;
      expect(custLoginResp.ok(), `Customer login failed with HTTP ${custLoginResp.status()}`).toBe(true);

      // 2. In the SAME BrowserContext, sign in as Merchant on merchantOrigin.
      await merchantPage.goto(`${merchantOrigin}/s/${encodeURIComponent(merchantCfg.storeSlug)}/auth`);
      await merchantPage.getByTestId('login-account-type-team').click();
      await merchantPage.locator('input[type="email"]').first().fill(merchantCfg.email);
      await merchantPage.locator('input[type="password"]').first().fill(merchantCfg.password);

      const merchLoginPromise = merchantPage.waitForResponse(
        r => r.url().includes(`/api/stores/${merchantCfg.storeSlug}/merchant/auth/login`) && r.request().method() === 'POST',
      );
      await merchantPage.locator('button[type="submit"]').first().click();
      const merchLoginResp = await merchLoginPromise;
      expect(merchLoginResp.ok(), `Merchant login failed with HTTP ${merchLoginResp.status()}`).toBe(true);

      const mfaInput = merchantPage.locator('#verify-totp-0');
      if (await mfaInput.isVisible({ timeout: 5_000 }).catch(() => false)) {
        const code = await reserveFreshTotpCode(merchantCfg.totpSecret, `merchant-iso:${merchantCfg.storeSlug}:${merchantCfg.email}`);
        await mfaInput.fill(code);
        const verifyPromise = merchantPage.waitForResponse(
          r => r.url().includes('/auth/mfa/verify') && r.request().method() === 'POST',
        );
        await mfaInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
        const verifyResp = await verifyPromise;
        expect(verifyResp.ok(), `Merchant MFA verify failed with HTTP ${verifyResp.status()}`).toBe(true);
      }

      await expect(merchantPage).toHaveURL(new RegExp(`/s/${merchantCfg.storeSlug}/merchant`), { timeout: 15_000 });

      // 3. Verify both sessions are simultaneously active on their own origins.
      const custMeStatusBefore = await storefrontPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/auth/me`, { credentials: 'same-origin' });
        return res.status;
      }, customerCfg.storeSlug);
      expect(custMeStatusBefore).toBe(200);

      const merchMeStatusBefore = await merchantPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/merchant/auth/me`, { credentials: 'same-origin' });
        return res.status;
      }, merchantCfg.storeSlug);
      expect(merchMeStatusBefore).toBe(200);

      // 4. Log out Customer on storefrontOrigin; Merchant session on merchantOrigin must remain 200.
      const custLogoutStatus = await storefrontPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/auth/logout`, {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'X-CSRF': '1' },
        });
        return res.status;
      }, customerCfg.storeSlug);
      expect(custLogoutStatus).toBe(204);

      const custMeStatusAfter = await storefrontPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/auth/me`, { credentials: 'same-origin' });
        return res.status;
      }, customerCfg.storeSlug);
      expect(custMeStatusAfter).toBe(401);

      const merchMeStatusAfter = await merchantPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/merchant/auth/me`, { credentials: 'same-origin' });
        return res.status;
      }, merchantCfg.storeSlug);
      expect(merchMeStatusAfter).toBe(200);

      // 5. Cleanly log out Merchant session.
      const merchLogoutStatus = await merchantPage.evaluate(async slug => {
        const res = await fetch(`/api/stores/${slug}/merchant/auth/logout`, {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'X-CSRF': '1' },
        });
        return res.status;
      }, merchantCfg.storeSlug);
      expect(merchLogoutStatus).toBe(204);
    } finally {
      await storefrontPage.close().catch(() => {});
      await merchantPage.close().catch(() => {});
    }
  });

  test('Company origin authenticates FoundingOwner and serves GET /api/companies/{companySlug}/auth/me', async () => {
    const portalUrls = resolvePortalE2EUrls();
    const companyCfg = getCompanyE2EConfig();

    const api = await playwrightRequest.newContext({
      baseURL: portalUrls.company,
      ignoreHTTPSErrors: true,
    });

    try {
      const loginResp = await api.post(`/api/companies/${encodeURIComponent(companyCfg.companySlug)}/auth/login`, {
        headers: {
          'X-CSRF': '1',
          Origin: portalUrls.company,
        },
        data: {
          email: companyCfg.email,
          password: companyCfg.password,
        },
      });
      expect(loginResp.status(), `Company login failed with HTTP ${loginResp.status()}`).toBe(200);

      const meResp = await api.get(`/api/companies/${encodeURIComponent(companyCfg.companySlug)}/auth/me`);
      expect(meResp.status()).toBe(200);
      const meBody = (await meResp.json()) as { email?: string; role?: string };
      expect(meBody.email?.toLowerCase()).toBe(companyCfg.email.toLowerCase());

      const logoutResp = await api.post(`/api/companies/${encodeURIComponent(companyCfg.companySlug)}/auth/logout`, {
        headers: {
          'X-CSRF': '1',
          Origin: portalUrls.company,
        },
      });
      expect(logoutResp.status()).toBe(204);
    } finally {
      await api.dispose();
    }
  });

  test('Cross-Portal Cookie Replay: Storefront Customer cookie is absent on Merchant origin and rejected with 401 by SqlSessionTicketStore', async ({
    anonContext,
  }) => {
    const portalUrls = resolvePortalE2EUrls();
    test.skip(
      !hasDistinctPortalOrigins(portalUrls),
      'Requires 4 distinct portal origins (configured in CI via PLAYWRIGHT_{PLATFORM,COMPANY,MERCHANT,STOREFRONT}_URL).',
    );

    const storefrontOrigin = portalUrls.storefront;
    const merchantOrigin = portalUrls.merchant;
    const customerCfg = getCustomerE2EConfig();

    const storefrontPage = await anonContext.newPage();
    try {
      // 1. Sign in Customer on storefrontOrigin.
      await storefrontPage.goto(`${storefrontOrigin}/s/${encodeURIComponent(customerCfg.storeSlug)}/auth`);
      await storefrontPage.locator('input[type="email"]').first().fill(customerCfg.email);
      await storefrontPage.locator('input[type="password"]').first().fill(customerCfg.password);

      const custLoginPromise = storefrontPage.waitForResponse(
        r => r.url().includes(`/api/stores/${customerCfg.storeSlug}/auth/login`) && r.request().method() === 'POST',
      );
      await storefrontPage.locator('button[type="submit"]').first().click();
      const custLoginResp = await custLoginPromise;
      expect(custLoginResp.ok(), `Customer login failed with HTTP ${custLoginResp.status()}`).toBe(true);

      // 2. Read __Host-RetailFlow.Session from BrowserContext.cookies(storefrontOrigin) (never document.cookie).
      const storefrontCookies = await anonContext.cookies(storefrontOrigin);
      const sessionCookie = storefrontCookies.find(c => c.name === '__Host-RetailFlow.Session');
      expect(sessionCookie, 'Expected __Host-RetailFlow.Session cookie on storefront origin').toBeDefined();
      expect(sessionCookie!.httpOnly).toBe(true);

      // 3. Verify browser cookie jar does NOT expose the storefront cookie to merchantOrigin.
      const merchantCookies = await anonContext.cookies(merchantOrigin);
      expect(merchantCookies.find(c => c.name === '__Host-RetailFlow.Session')).toBeUndefined();

      // 4. Replay the raw Cookie header manually via APIRequestContext to Merchant endpoint on merchantOrigin.
      // Host=merchant + Endpoint=Merchant passes PortalHostBoundaryMiddleware; SqlSessionTicketStore MUST reject (401, not 421).
      const replayRequest = await playwrightRequest.newContext({
        baseURL: merchantOrigin,
        ignoreHTTPSErrors: true,
      });
      try {
        const replayResp = await replayRequest.get(
          `/api/stores/${encodeURIComponent(customerCfg.storeSlug)}/merchant/auth/me`,
          {
            headers: {
              Cookie: `${sessionCookie!.name}=${sessionCookie!.value}`,
            },
          },
        );
        expect(replayResp.status()).toBe(401);
      } finally {
        await replayRequest.dispose();
      }
    } finally {
      await storefrontPage.close().catch(() => {});
    }
  });
});
