import assert from 'node:assert/strict';
import test from 'node:test';
import {
  computeTotp,
  getCustomerE2EConfig,
  getMerchantE2EConfig,
  getPlatformAdminE2EConfig,
  getStoreSlug,
  hasMerchantE2EConfig,
  hasPlatformAdminE2EConfig,
  resolveE2EBaseUrl,
  resolvePortalE2EUrls,
} from './e2e-env.ts';

test('resolveE2EBaseUrl defaults to local Product Host HTTPS port outside CI', () => {
  const url = resolveE2EBaseUrl({});
  assert.equal(url, 'https://localhost:56062');
});

test('resolveE2EBaseUrl throws in CI when PLAYWRIGHT_BASE_URL is missing', () => {
  assert.throws(
    () => resolveE2EBaseUrl({ CI: 'true' }),
    /PLAYWRIGHT_BASE_URL is required in CI/,
  );
});

test('resolveE2EBaseUrl rejects invalid URLs', () => {
  assert.throws(
    () => resolveE2EBaseUrl({ PLAYWRIGHT_BASE_URL: 'not-a-valid-url' }),
    /Invalid PLAYWRIGHT_BASE_URL/,
  );
});

test('resolveE2EBaseUrl rejects non-loopback production-like targets by default', () => {
  assert.throws(
    () => resolveE2EBaseUrl({ PLAYWRIGHT_BASE_URL: 'https://shop.retailflow.com' }),
    /Refusing to run E2E against potential production target/,
  );
  assert.throws(
    () => resolveE2EBaseUrl({ PLAYWRIGHT_BASE_URL: 'https://staging.example.com' }),
    /Refusing to run E2E against non-loopback target/,
  );
});

test('resolveE2EBaseUrl rejects production hostnames even when non-local override is set', () => {
  assert.throws(
    () =>
      resolveE2EBaseUrl({
        PLAYWRIGHT_BASE_URL: 'https://prod.retailflow.com',
        E2E_ALLOW_NON_LOCAL_TARGET: 'true',
      }),
    /Refusing to run E2E against potential production target/,
  );
});

test('resolveE2EBaseUrl accepts loopback IPv4, localhost, and IPv6', () => {
  assert.equal(
    resolveE2EBaseUrl({ CI: 'true', PLAYWRIGHT_BASE_URL: 'https://127.0.0.1:56062/' }),
    'https://127.0.0.1:56062',
  );
  assert.equal(
    resolveE2EBaseUrl({ PLAYWRIGHT_BASE_URL: 'https://localhost:56062' }),
    'https://localhost:56062',
  );
  assert.equal(
    resolveE2EBaseUrl({ PLAYWRIGHT_BASE_URL: 'https://[::1]:56062' }),
    'https://[::1]:56062',
  );
});

test('resolvePortalE2EUrls validates all 4 *.e2e.test origins in CI and rejects arbitrary external hosts', () => {
  assert.throws(
    () =>
      resolveE2EBaseUrl({
        PLAYWRIGHT_BASE_URL: 'https://evil.example.com:56062',
        E2E_ALLOW_NON_LOCAL_TARGET: 'true',
      }),
    /unapproved non-loopback host/i,
  );

  assert.throws(
    () =>
      resolvePortalE2EUrls({
        CI: 'true',
        PLAYWRIGHT_BASE_URL: 'https://storefront.e2e.test:56062',
        E2E_ALLOW_NON_LOCAL_TARGET: 'true',
      }),
    /PLAYWRIGHT_PLATFORM_URL is required in CI/,
  );

  assert.deepEqual(
    resolvePortalE2EUrls({
      CI: 'true',
      PLAYWRIGHT_BASE_URL: 'https://storefront.e2e.test:56062',
      PLAYWRIGHT_PLATFORM_URL: 'https://platform.e2e.test:56062',
      PLAYWRIGHT_COMPANY_URL: 'https://company.e2e.test:56062',
      PLAYWRIGHT_MERCHANT_URL: 'https://merchant.e2e.test:56062',
      PLAYWRIGHT_STOREFRONT_URL: 'https://storefront.e2e.test:56062',
      E2E_ALLOW_NON_LOCAL_TARGET: 'true',
    }),
    {
      platform: 'https://platform.e2e.test:56062',
      company: 'https://company.e2e.test:56062',
      merchant: 'https://merchant.e2e.test:56062',
      storefront: 'https://storefront.e2e.test:56062',
    },
  );
});

test('getCustomerE2EConfig throws when credentials are missing (no hardcoded fallback)', () => {
  assert.throws(
    () => getCustomerE2EConfig({ E2E_STORE_SLUG: 'cedar' }),
    /Missing required E2E environment variable: E2E_CUSTOMER_EMAIL/,
  );
  assert.throws(
    () => getCustomerE2EConfig({ E2E_STORE_SLUG: 'cedar', E2E_CUSTOMER_EMAIL: 'c@cedar.test' }),
    /Missing required E2E environment variable: E2E_CUSTOMER_PASSWORD/,
  );
});

test('getMerchantE2EConfig throws when merchant credentials or Store B slug are missing (no silent skip)', () => {
  assert.throws(
    () => getMerchantE2EConfig({ E2E_STORE_SLUG: 'cedar' }),
    /Missing required E2E environment variable: E2E_MERCHANT_EMAIL/,
  );
  assert.throws(
    () =>
      getMerchantE2EConfig({
        E2E_STORE_SLUG: 'cedar',
        E2E_MERCHANT_EMAIL: 'm@cedar.test',
        E2E_MERCHANT_PASSWORD: 'StrongTestPassword123!',
      }),
    /Missing required E2E environment variable: E2E_STORE_B_SLUG/,
  );
});

test('getMerchantE2EConfig requires the exact seeded TOTP secret', () => {
  const base = {
    E2E_STORE_SLUG: 'cedar',
    E2E_MERCHANT_EMAIL: 'merchant-e2e@cedar.test',
    E2E_MERCHANT_PASSWORD: 'StrongTestPassword123!',
    E2E_STORE_B_SLUG: 'olive',
  };

  assert.throws(
    () => getMerchantE2EConfig(base),
    /Missing required E2E environment variable: E2E_MERCHANT_TOTP_SECRET/,
  );

  const validTotpSecret = 'A'.repeat(32);
  const config = getMerchantE2EConfig({
    ...base,
    E2E_MERCHANT_TOTP_SECRET: validTotpSecret,
  });
  assert.equal(config.totpSecret, validTotpSecret);
});

test('getStoreSlug throws in CI when E2E_STORE_SLUG is missing and defaults locally', () => {
  assert.equal(getStoreSlug({}), 'cedar');
  assert.throws(
    () => getStoreSlug({ CI: 'true' }),
    /Missing required E2E environment variable: E2E_STORE_SLUG/,
  );
});

test('computeTotp matches RFC 6238 SHA-1 test vector for JBSWY3DPEHPK3PXP at t=0', () => {
  // Base32 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ' = ASCII '12345678901234567890'
  // RFC 6238 Table 1 at T=59s (step 1) -> 287082 (6-digit mod 10^6 of 94287082)
  const code = computeTotp('GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', 59_000);
  assert.equal(code, '287082');
});

test('getPlatformAdminE2EConfig enforces all required Platform Admin + TOTP variables', () => {
  assert.throws(
    () => getPlatformAdminE2EConfig({}),
    /Missing required E2E environment variable: E2E_PLATFORM_ADMIN_EMAIL/,
  );
  assert.throws(
    () => getPlatformAdminE2EConfig({ E2E_PLATFORM_ADMIN_EMAIL: 'admin@retailflow.test' }),
    /Missing required E2E environment variable: E2E_PLATFORM_ADMIN_PASSWORD/,
  );
  assert.throws(
    () =>
      getPlatformAdminE2EConfig({
        E2E_PLATFORM_ADMIN_EMAIL: 'admin@retailflow.test',
        E2E_PLATFORM_ADMIN_PASSWORD: 'StrongAdminTestPassword123!',
      }),
    /Missing required E2E environment variable: E2E_PLATFORM_ADMIN_TOTP_SECRET/,
  );

  const secret = 'B'.repeat(32);
  const config = getPlatformAdminE2EConfig({
    E2E_PLATFORM_ADMIN_EMAIL: 'admin@retailflow.test',
    E2E_PLATFORM_ADMIN_PASSWORD: 'StrongAdminTestPassword123!',
    E2E_PLATFORM_ADMIN_TOTP_SECRET: secret,
  });
  assert.equal(config.email, 'admin@retailflow.test');
  assert.equal(config.totpSecret, secret);
});

test('readiness predicates accurately report missing vs complete configs without throwing', () => {
  assert.equal(hasMerchantE2EConfig({}), false);
  assert.equal(
    hasMerchantE2EConfig({
      E2E_MERCHANT_EMAIL: 'm@cedar.test',
      E2E_MERCHANT_PASSWORD: 'StrongPassword123!',
      E2E_STORE_B_SLUG: 'olive',
      E2E_MERCHANT_TOTP_SECRET: 'A'.repeat(32),
    }),
    true,
  );
  assert.equal(hasPlatformAdminE2EConfig({}), false);
  assert.equal(
    hasPlatformAdminE2EConfig({
      E2E_PLATFORM_ADMIN_EMAIL: 'admin@retailflow.test',
      E2E_PLATFORM_ADMIN_PASSWORD: 'StrongPassword123!',
      E2E_PLATFORM_ADMIN_TOTP_SECRET: 'B'.repeat(32),
    }),
    true,
  );
});
