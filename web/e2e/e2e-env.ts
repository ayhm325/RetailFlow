import { createHmac } from 'node:crypto';

const LOOPBACK_HOSTS = new Set(['localhost', '127.0.0.1', '::1', '[::1]']);
const APPROVED_NON_LOCAL_E2E_HOST_PATTERN = /^[a-z0-9-]+\.e2e\.test$/i;
const PRODUCTION_HOST_PATTERNS = [
  /(^|\.)prod(uction)?\./i,
  /\.retailflow\./i,
  /^retailflow\.com$/i,
];
const BASE32_ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

export function requireEnvVar(
  name: string,
  env: Record<string, string | undefined> = process.env,
): string {
  const value = env[name]?.trim();
  if (!value) {
    throw new Error(
      `Missing required E2E environment variable: ${name}. Refusing to skip or fall back to hardcoded defaults.`,
    );
  }
  return value;
}

function validateE2EUrl(
  raw: string,
  envVarName: string,
  env: Record<string, string | undefined>,
): string {
  let parsed: URL;
  try {
    parsed = new URL(raw);
  } catch {
    throw new Error(`Invalid ${envVarName}: "${raw}".`);
  }

  if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
    throw new Error(
      `Unsupported ${envVarName} protocol "${parsed.protocol}". Expected https: or http:.`,
    );
  }

  const hostname = parsed.hostname.toLowerCase();
  const isLoopback = LOOPBACK_HOSTS.has(hostname);

  if (PRODUCTION_HOST_PATTERNS.some(pattern => pattern.test(hostname))) {
    throw new Error(
      `Refusing to run E2E against potential production target "${hostname}".`,
    );
  }

  if (!isLoopback) {
    if (env.E2E_ALLOW_NON_LOCAL_TARGET !== 'true') {
      throw new Error(
        `Refusing to run E2E against non-loopback target "${hostname}". Set E2E_ALLOW_NON_LOCAL_TARGET=true only for explicitly isolated *.e2e.test targets.`,
      );
    }
    if (!APPROVED_NON_LOCAL_E2E_HOST_PATTERN.test(hostname)) {
      throw new Error(
        `Refusing to run E2E against unapproved non-loopback host "${hostname}". Only *.e2e.test hosts are permitted with E2E_ALLOW_NON_LOCAL_TARGET=true.`,
      );
    }
  }

  return parsed.origin;
}

export function resolveE2EBaseUrl(
  env: Record<string, string | undefined> = process.env,
): string {
  const isCi = env.CI === 'true';
  const raw = env.PLAYWRIGHT_BASE_URL?.trim();

  if (!raw) {
    if (isCi) {
      throw new Error(
        'PLAYWRIGHT_BASE_URL is required in CI and must not fall back to a default URL.',
      );
    }
    return 'https://localhost:56062';
  }

  return validateE2EUrl(raw, 'PLAYWRIGHT_BASE_URL', env);
}

export interface PortalE2EUrls {
  platform: string;
  company: string;
  merchant: string;
  storefront: string;
}

export function resolvePortalE2EUrls(
  env: Record<string, string | undefined> = process.env,
): PortalE2EUrls {
  const isCi = env.CI === 'true';
  const fallback = resolveE2EBaseUrl(env);

  const resolvePortal = (varName: string): string => {
    const raw = env[varName]?.trim();
    if (!raw) {
      if (isCi) {
        throw new Error(
          `${varName} is required in CI and must not fall back to PLAYWRIGHT_BASE_URL.`,
        );
      }
      return fallback;
    }
    return validateE2EUrl(raw, varName, env);
  };

  return {
    platform: resolvePortal('PLAYWRIGHT_PLATFORM_URL'),
    company: resolvePortal('PLAYWRIGHT_COMPANY_URL'),
    merchant: resolvePortal('PLAYWRIGHT_MERCHANT_URL'),
    storefront: resolvePortal('PLAYWRIGHT_STOREFRONT_URL'),
  };
}

export function getStoreSlug(
  env: Record<string, string | undefined> = process.env,
): string {
  if (env.CI === 'true') {
    return requireEnvVar('E2E_STORE_SLUG', env);
  }
  return env.E2E_STORE_SLUG?.trim() || 'cedar';
}

export function getCustomerE2EConfig(
  env: Record<string, string | undefined> = process.env,
) {
  return {
    storeSlug: getStoreSlug(env),
    email: requireEnvVar('E2E_CUSTOMER_EMAIL', env),
    password: requireEnvVar('E2E_CUSTOMER_PASSWORD', env),
  };
}

export function getMerchantE2EConfig(
  env: Record<string, string | undefined> = process.env,
) {
  return {
    storeSlug: getStoreSlug(env),
    email: requireEnvVar('E2E_MERCHANT_EMAIL', env),
    password: requireEnvVar('E2E_MERCHANT_PASSWORD', env),
    storeBSlug: requireEnvVar('E2E_STORE_B_SLUG', env),
    totpSecret: requireEnvVar('E2E_MERCHANT_TOTP_SECRET', env),
  };
}

export function getCompanyE2EConfig(
  env: Record<string, string | undefined> = process.env,
) {
  const storeSlug = getStoreSlug(env);
  return {
    companySlug: env.E2E_COMPANY_SLUG?.trim() || `${storeSlug}-craft`,
    email: env.E2E_FOUNDING_OWNER_EMAIL?.trim() || `founding-owner+${storeSlug}@cedar.test`,
    password: env.E2E_FOUNDING_OWNER_PASSWORD?.trim() || requireEnvVar('E2E_MERCHANT_PASSWORD', env),
  };
}

export function getPlatformAdminE2EConfig(
  env: Record<string, string | undefined> = process.env,
) {
  return {
    email: requireEnvVar('E2E_PLATFORM_ADMIN_EMAIL', env),
    password: requireEnvVar('E2E_PLATFORM_ADMIN_PASSWORD', env),
    totpSecret: requireEnvVar('E2E_PLATFORM_ADMIN_TOTP_SECRET', env),
  };
}

export function hasMerchantE2EConfig(
  env: Record<string, string | undefined> = process.env,
): boolean {
  return Boolean(
    env.E2E_MERCHANT_EMAIL?.trim() &&
      env.E2E_MERCHANT_PASSWORD?.trim() &&
      env.E2E_STORE_B_SLUG?.trim() &&
      env.E2E_MERCHANT_TOTP_SECRET?.trim(),
  );
}

export function hasPlatformAdminE2EConfig(
  env: Record<string, string | undefined> = process.env,
): boolean {
  return Boolean(
    env.E2E_PLATFORM_ADMIN_EMAIL?.trim() &&
      env.E2E_PLATFORM_ADMIN_PASSWORD?.trim() &&
      env.E2E_PLATFORM_ADMIN_TOTP_SECRET?.trim(),
  );
}

export const E2E_AUTH_STORAGE_PATHS = {
  merchant: 'web/e2e/.auth/merchant.json',
  platformAdmin: 'web/e2e/.auth/platform-admin.json',
} as const;

function decodeBase32(base32: string): Buffer {
  const cleaned = base32.toUpperCase().replace(/[^A-Z2-7]/g, '');
  let bits = 0;
  let value = 0;
  const bytes: number[] = [];

  for (const char of cleaned) {
    const idx = BASE32_ALPHABET.indexOf(char);
    if (idx === -1) continue;
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }

  return Buffer.from(bytes);
}

/**
 * Generates an RFC 6238 6-digit SHA-1 TOTP code (30s step) for test MFA verification.
 */
export function computeTotp(
  base32Secret: string,
  timestampMs: number = Date.now(),
): string {
  const key = decodeBase32(base32Secret);
  const counter = Math.floor(timestampMs / 1000 / 30);
  const counterBuffer = Buffer.alloc(8);
  counterBuffer.writeBigUInt64BE(BigInt(counter), 0);

  const hmac = createHmac('sha1', key).update(counterBuffer).digest();
  const offset = hmac[hmac.length - 1] & 0x0f;
  const binary =
    ((hmac[offset] & 0x7f) << 24) |
    ((hmac[offset + 1] & 0xff) << 16) |
    ((hmac[offset + 2] & 0xff) << 8) |
    (hmac[offset + 3] & 0xff);

  return String(binary % 1_000_000).padStart(6, '0');
}
