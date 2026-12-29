import { expect, test } from '@playwright/test';
import { reserveFreshTotpCode as reserveSharedTotpCode } from './auth-fixtures.ts';
import { getMerchantE2EConfig } from './e2e-env.ts';

const MERCHANT_CONFIG = getMerchantE2EConfig();
const STORE_SLUG = MERCHANT_CONFIG.storeSlug;
const STORE_B_SLUG = MERCHANT_CONFIG.storeBSlug;
const MERCHANT_EMAIL = MERCHANT_CONFIG.email;
const MERCHANT_PASSWORD = MERCHANT_CONFIG.password;
const PEER_EMAIL = process.env.E2E_MERCHANT_PEER_EMAIL?.trim() || 'merchant-peer-e2e@cedar.test';

const SENSITIVE_KEY_PATTERN =
  /(token|secret|password|credential|securitystamp|authenticatorkey|hash)/i;

// Reuse the single shared 0o600-locked TOTP step counter across all E2E specs in this CI run.
function reserveFreshTotpCode(): Promise<string> {
  return reserveSharedTotpCode(
    MERCHANT_CONFIG.totpSecret,
    `merchant:${STORE_SLUG}:${MERCHANT_EMAIL}`,
  );
}

const ALLOWED_OWNER_DTO_KEYS = new Set([
  'userId',
  'displayName',
  'email',
  'role',
  'isActive',
  'emailConfirmed',
  'mfaEnrollmentStatus',
  'createdAtUtc',
]);
const ALLOWED_INVITATION_DTO_KEYS = new Set([
  'id',
  'storeId',
  'intendedEmail',
  'role',
  'status',
  'invitedByUserId',
  'createdAtUtc',
  'expiresAtUtc',
  'acceptedAtUtc',
  'revokedAtUtc',
]);

function assertAllowedDtoKeys(record: Record<string, unknown>, allowed: Set<string>, contextLabel: string) {
  for (const key of Object.keys(record)) {
    expect(allowed.has(key), `Unexpected DTO field "${key}" in ${contextLabel}`).toBe(true);
  }
}

function assertNoSensitiveKeys(payload: unknown, contextLabel: string, currentPath = '$') {
  if (payload === null || payload === undefined || typeof payload !== 'object') {
    return;
  }
  if (Array.isArray(payload)) {
    payload.forEach((item, index) => assertNoSensitiveKeys(item, contextLabel, `${currentPath}[${index}]`));
    return;
  }
  for (const [key, value] of Object.entries(payload as Record<string, unknown>)) {
    expect(
      SENSITIVE_KEY_PATTERN.test(key),
      `Unexpected sensitive field "${key}" at ${currentPath} in ${contextLabel}`,
    ).toBe(false);
    assertNoSensitiveKeys(value, contextLabel, `${currentPath}.${key}`);
  }
}

test.describe('Merchant Owners Management — Live Product Host E2E', () => {
  test('C-01..C-07: real UI invite/resend/revoke/deactivate/reactivate, self-deactivation conflict API check, cross-store isolation, and recursive DTO sanitization', async ({ page }) => {
    test.setTimeout(240_000);

    const consoleErrors: string[] = [];
    const pageErrors: string[] = [];
    page.on('console', msg => {
      if (msg.type() === 'error') {
        const text = msg.text();
        if (/status of (401|403|404|409|410)\b/.test(text)) return;
        consoleErrors.push(text);
      }
    });
    page.on('pageerror', err => pageErrors.push(err.message));

    // Authenticate through the real Product Host login + MFA verification flow using stable login IDs.
    await page.goto(`/s/${STORE_SLUG}/auth`);
    const loginEmailInput = page.locator('#loginEmail');
    const loginPasswordInput = page.locator('#loginPassword');
    await loginEmailInput.fill(MERCHANT_EMAIL);
    await loginPasswordInput.fill(MERCHANT_PASSWORD);

    const loginRespPromise = page.waitForResponse(
      r => r.url().includes(`/api/stores/${STORE_SLUG}/auth/login`) && r.request().method() === 'POST',
    );
    await loginEmailInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
    const loginResp = await loginRespPromise;
    expect(loginResp.ok(), `Seeded merchant login failed with HTTP ${loginResp.status()}`).toBe(true);

    const mfaInput = page.locator('#verify-totp-0');
    await expect(mfaInput).toBeVisible({ timeout: 15_000 });
    await mfaInput.fill(await reserveFreshTotpCode());

    const verifyRespPromise = page.waitForResponse(
      r => r.url().includes('/auth/mfa/verify') && r.request().method() === 'POST',
    );
    await mfaInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
    const verifyResp = await verifyRespPromise;
    expect(verifyResp.ok(), `Seeded merchant MFA verification failed with HTTP ${verifyResp.status()}`).toBe(true);

    // C-01 (UI + real API): load /s/{slug}/merchant/owners and verify persisted equal owners (no hierarchy).
    const ownersListRespPromise = page.waitForResponse(
      r => r.url().includes(`/api/stores/${STORE_SLUG}/merchant/owners`) && r.request().method() === 'GET',
    );
    const invListRespPromise = page.waitForResponse(
      r => r.url().includes(`/api/stores/${STORE_SLUG}/merchant/owner-invitations`) && r.request().method() === 'GET',
    );

    await page.goto(`/s/${STORE_SLUG}/merchant/owners`);
    const ownersResp = await ownersListRespPromise;
    const invResp = await invListRespPromise;
    expect(ownersResp.status()).toBe(200);
    expect(invResp.status()).toBe(200);

    const owners = (await ownersResp.json()) as Array<{ userId: string; email: string; isActive: boolean }>;
    const initialInvitations = (await invResp.json()) as Array<Record<string, unknown>>;
    assertNoSensitiveKeys(owners, 'GET owners');
    assertNoSensitiveKeys(initialInvitations, 'GET owner-invitations');
    owners.forEach((o, i) => assertAllowedDtoKeys(o as unknown as Record<string, unknown>, ALLOWED_OWNER_DTO_KEYS, `GET owners[${i}]`));
    initialInvitations.forEach((inv, i) => assertAllowedDtoKeys(inv, ALLOWED_INVITATION_DTO_KEYS, `GET owner-invitations[${i}]`));

    const currentOwner = owners.find(o => o.email.toLowerCase() === MERCHANT_EMAIL.toLowerCase());
    const peerOwner = owners.find(o => o.email.toLowerCase() === PEER_EMAIL.toLowerCase());
    expect(currentOwner, 'Seeded primary test merchant owner must exist').toBeTruthy();
    expect(peerOwner, 'Seeded peer test merchant owner must exist').toBeTruthy();

    await expect(page.getByTestId(`owner-row-${MERCHANT_EMAIL.toLowerCase()}`)).toBeVisible();
    await expect(page.getByTestId(`owner-row-${PEER_EMAIL.toLowerCase()}`)).toBeVisible();
    await expect(page.getByText(/Primary Owner|Secondary Owner/i)).toHaveCount(0);

    // C-02 (UI + real API): real invitation creation with fresh TOTP.
    const uniqueInviteEmail = `rf18-live-${Date.now()}@cedar.test`;
    const inviteTotp = await reserveFreshTotpCode();
    const inviteRespPromise = page.waitForResponse(
      r => r.url().endsWith(`/api/stores/${STORE_SLUG}/merchant/owner-invitations`) && r.request().method() === 'POST',
    );
    await page.locator('#ownerInviteEmail').fill(uniqueInviteEmail);
    await page.locator('#ownerTotpCode').fill(inviteTotp);
    await page.locator('form button[type="submit"]').click();

    const inviteResp = await inviteRespPromise;
    expect(inviteResp.status()).toBe(201);
    const createdInv = (await inviteResp.json()) as { id: string; status: string; expiresAtUtc: string };
    assertNoSensitiveKeys(createdInv, 'POST owner-invitations');
    expect(createdInv.status).toBe('Pending');
    await expect(page.getByText(uniqueInviteEmail)).toBeVisible();

    // C-03 (Real UI button clicks + fresh GET persistence verification): resend and revoke.
    const invitationRow = page.getByTestId(`invitation-row-${createdInv.id}`);

    const resendTotp = await reserveFreshTotpCode();
    const resendRespPromise = page.waitForResponse(
      r => r.url().endsWith(`/api/stores/${STORE_SLUG}/merchant/owner-invitations/${createdInv.id}/resend`) && r.request().method() === 'POST',
    );
    await page.locator('#ownerTotpCode').fill(resendTotp);
    await invitationRow.getByRole('button', { name: /Resend|إعادة إرسال/ }).click();

    const resendResp = await resendRespPromise;
    expect(resendResp.status()).toBe(200);
    const resentInv = (await resendResp.json()) as { id: string; status: string; expiresAtUtc: string };
    assertNoSensitiveKeys(resentInv, 'POST resend invitation');
    expect(new Date(resentInv.expiresAtUtc).getTime()).toBeGreaterThanOrEqual(
      new Date(createdInv.expiresAtUtc).getTime(),
    );
    await expect(page.getByRole('status')).toBeVisible();

    const revokeRespPromise = page.waitForResponse(
      r => r.url().endsWith(`/api/stores/${STORE_SLUG}/merchant/owner-invitations/${createdInv.id}/revoke`) && r.request().method() === 'POST',
    );
    await invitationRow.getByRole('button', { name: /Revoke|إلغاء/ }).click();
    const revokeResp = await revokeRespPromise;
    expect(revokeResp.status()).toBe(204);

    // Fresh API read confirms persisted Revoked state (not just optimistic UI).
    const freshInvListResp = await page.request.get(`/api/stores/${STORE_SLUG}/merchant/owner-invitations`);
    expect(freshInvListResp.status()).toBe(200);
    const freshInvList = (await freshInvListResp.json()) as Array<{ id: string; status: string }>;
    assertNoSensitiveKeys(freshInvList, 'GET owner-invitations after revoke');
    expect(freshInvList.find(i => i.id === createdInv.id)?.status).toBe('Revoked');

    // C-04 (Phase 2.3.2 deactivation separation): merchant-side global user deactivation/reactivation
    // endpoints are intentionally disabled (410 Gone); account-scoped membership revoke/reactivate
    // is the canonical path under /api/merchant-accounts/{merchantAccountId}/memberships/{membershipId}/*.
    const peerRow = page.getByTestId(`owner-row-${PEER_EMAIL.toLowerCase()}`);

    const deactivateTotp = await reserveFreshTotpCode();
    const deactivateRespPromise = page.waitForResponse(
      r => r.url().endsWith(`/api/stores/${STORE_SLUG}/merchant/owners/${peerOwner!.userId}/deactivate`) && r.request().method() === 'POST',
    );
    await page.locator('#ownerTotpCode').fill(deactivateTotp);
    await peerRow.getByRole('button', { name: /Deactivate|تعطيل/ }).click();
    const deactivateResp = await deactivateRespPromise;
    expect(deactivateResp.status()).toBe(410);
    const deactivateProblem = (await deactivateResp.json()) as { code?: string };
    expect(deactivateProblem.code).toBe('global_user_deactivation_disabled_for_merchant');

    // Fresh API read confirms peer owner remains active (fail-closed).
    const afterDeactivate = (await (await page.request.get(`/api/stores/${STORE_SLUG}/merchant/owners`)).json()) as Array<{ userId: string; isActive: boolean }>;
    expect(afterDeactivate.find(o => o.userId === peerOwner!.userId)?.isActive).toBe(true);

    const reactivateTotp = await reserveFreshTotpCode();
    const reactivateResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owners/${peerOwner!.userId}/reactivate`,
      {
        headers: { 'X-CSRF': '1' },
        data: { twoFactorCode: reactivateTotp, reason: 'Phase 2.3.2 disabled endpoint check' },
      },
    );
    expect(reactivateResp.status()).toBe(410);
    const reactivateProblem = (await reactivateResp.json()) as { code?: string };
    expect(reactivateProblem.code).toBe('global_user_reactivation_disabled_for_merchant');

    // C-05 (Authenticated API check): legacy self-deactivation endpoint is also 410 Gone.
    const selfTotp = await reserveFreshTotpCode();
    const selfDeactivateResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owners/${currentOwner!.userId}/deactivate`,
      {
        headers: { 'X-CSRF': '1' },
        data: { twoFactorCode: selfTotp, reason: 'Phase 2.3.2 disabled endpoint check' },
      },
    );
    expect(selfDeactivateResp.status()).toBe(410);
    const selfProblem = (await selfDeactivateResp.json()) as { code?: string };
    expect(selfProblem.code).toBe('global_user_deactivation_disabled_for_merchant');

    // C-06 (Authenticated API check): real cross-store tenant isolation (Store A session -> Store B resources).
    const crossOwnersResp = await page.request.get(`/api/stores/${STORE_B_SLUG}/merchant/owners`);
    expect([403, 404]).toContain(crossOwnersResp.status());
    const crossOwnersBody = await crossOwnersResp.text();
    expect(crossOwnersBody).not.toContain(MERCHANT_EMAIL);
    expect(crossOwnersBody).not.toContain(PEER_EMAIL);

    const crossInvResp = await page.request.get(`/api/stores/${STORE_B_SLUG}/merchant/owner-invitations`);
    expect([403, 404]).toContain(crossInvResp.status());
    const crossInvBody = await crossInvResp.text();
    expect(crossInvBody).not.toContain(uniqueInviteEmail);

    // C-07: Zero page errors or unexpected console errors.
    expect(pageErrors, `Page errors: ${pageErrors.join('; ')}`).toEqual([]);
    expect(consoleErrors, `Console errors: ${consoleErrors.join('; ')}`).toEqual([]);
  });
});
