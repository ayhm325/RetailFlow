import { expect, test } from './auth-fixtures.ts';
import { getCustomerE2EConfig, getMerchantE2EConfig, resolveE2EBaseUrl } from './e2e-env.ts';
import { reserveFreshTotpCode } from './auth-fixtures.ts';

function getAlternateLoopbackOrigin(baseOrigin: string): string {
  const url = new URL(baseOrigin);
  if (url.hostname === '127.0.0.1') {
    url.hostname = 'localhost';
  } else if (url.hostname === 'localhost') {
    url.hostname = '127.0.0.1';
  } else {
    throw new Error(`Expected loopback baseURL for multi-origin E2E test, got '${baseOrigin}'.`);
  }
  return url.origin;
}

test.describe('OD-PORTAL-02 Multi-Origin Session Isolation', () => {
  test('Customer and Merchant remain simultaneously signed in across distinct portal origins in one BrowserContext and log out independently', async ({
    anonContext,
  }) => {
    const storefrontOrigin = new URL(resolveE2EBaseUrl()).origin;
    const merchantOrigin = getAlternateLoopbackOrigin(storefrontOrigin);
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
});
