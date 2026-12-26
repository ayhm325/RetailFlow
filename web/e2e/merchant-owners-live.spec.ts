import { createHash } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { computeTotp, getMerchantE2EConfig } from './e2e-env.ts';

const MERCHANT_CONFIG = getMerchantE2EConfig();
const STORE_SLUG = MERCHANT_CONFIG.storeSlug;
const STORE_B_SLUG = MERCHANT_CONFIG.storeBSlug;
const MERCHANT_EMAIL = MERCHANT_CONFIG.email;
const MERCHANT_PASSWORD = MERCHANT_CONFIG.password;
const PEER_EMAIL = process.env.E2E_MERCHANT_PEER_EMAIL?.trim() || 'merchant-peer-e2e@cedar.test';

const FORBIDDEN_DTO_KEYS = [
  'tokenHash',
  'protectedDeliveryToken',
  'rawToken',
  'passwordHash',
  'securityStamp',
  'authenticatorKey',
];

const TOTP_RUN_ID =
  process.env.E2E_TOTP_RUN_ID ??
  process.env.GITHUB_RUN_ID ??
  String(process.ppid);
const TOTP_STEP_ID = createHash('sha256')
  .update(`${TOTP_RUN_ID}:${STORE_SLUG}:${MERCHANT_EMAIL}:${MERCHANT_CONFIG.totpSecret}`)
  .digest('hex')
  .slice(0, 20);
const TOTP_STEP_STATE_FILE = path.join(os.tmpdir(), `rf-e2e-merchant-totp-${TOTP_STEP_ID}.txt`);
const TOTP_STEP_LOCK_FILE = `${TOTP_STEP_STATE_FILE}.lock`;

async function reserveFreshTotpCode(): Promise<string> {
  while (true) {
    let lockFd: number;
    try {
      lockFd = fs.openSync(TOTP_STEP_LOCK_FILE, 'wx');
    } catch (error) {
      if ((error as NodeJS.ErrnoException).code === 'EEXIST') {
        await new Promise(resolve => setTimeout(resolve, 250));
        continue;
      }
      throw error;
    }

    try {
      let lastUsed = -1;
      if (fs.existsSync(TOTP_STEP_STATE_FILE)) {
        const parsed = Number.parseInt(fs.readFileSync(TOTP_STEP_STATE_FILE, 'utf8').trim(), 10);
        if (Number.isFinite(parsed)) {
          lastUsed = parsed;
        }
      }

      const currentStep = Math.floor(Date.now() / 30_000);
      if (currentStep > lastUsed) {
        fs.writeFileSync(TOTP_STEP_STATE_FILE, String(currentStep), 'utf8');
        return computeTotp(MERCHANT_CONFIG.totpSecret, currentStep * 30_000);
      }

      const msUntilNextStep = (lastUsed + 1) * 30_000 - Date.now() + 250;
      if (msUntilNextStep > 0) {
        await new Promise(resolve => setTimeout(resolve, msUntilNextStep));
      }
    } finally {
      fs.closeSync(lockFd);
      fs.rmSync(TOTP_STEP_LOCK_FILE, { force: true });
    }
  }
}

function assertNoSensitiveKeys(payload: unknown, contextLabel: string) {
  const serialized = JSON.stringify(payload);
  for (const key of FORBIDDEN_DTO_KEYS) {
    expect(serialized, `Unexpected sensitive field "${key}" in ${contextLabel}`).not.toContain(`"${key}"`);
  }
}

test.describe('Merchant Owners Management — Live Product Host E2E', () => {
  test('C-01..C-07: equal owners listing, invite/resend/revoke, peer deactivate/reactivate, self-deactivation conflict, cross-store isolation, and DTO sanitization', async ({ page }) => {
    test.setTimeout(240_000);

    const consoleErrors: string[] = [];
    const pageErrors: string[] = [];
    page.on('console', msg => {
      if (msg.type() === 'error') {
        const text = msg.text();
        if (/status of (401|403|404|409)\b/.test(text)) return;
        consoleErrors.push(text);
      }
    });
    page.on('pageerror', err => pageErrors.push(err.message));

    // Authenticate through the real Product Host login + MFA verification flow.
    await page.goto(`/s/${STORE_SLUG}/auth`);
    await page.getByLabel(/Email|البريد الإلكتروني/).fill(MERCHANT_EMAIL);
    await page.getByLabel(/Password|كلمة المرور/).fill(MERCHANT_PASSWORD);
    await page.getByRole('button', { name: /Sign In|تسجيل الدخول/ }).click();

    const mfaInput = page.locator('input[inputmode="numeric"], input[autocomplete="one-time-code"]').first();
    await expect(mfaInput).toBeVisible();
    await mfaInput.fill(await reserveFreshTotpCode());
    await page.getByRole('button', { name: /Verify|تحقق|Confirm|تأكيد/ }).click();

    // C-01: Navigate to real /s/{slug}/merchant/owners and verify persisted owners list (no hierarchy).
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

    const currentOwner = owners.find(o => o.email.toLowerCase() === MERCHANT_EMAIL.toLowerCase());
    const peerOwner = owners.find(o => o.email.toLowerCase() === PEER_EMAIL.toLowerCase());
    expect(currentOwner, 'Seeded primary test merchant owner must exist').toBeTruthy();
    expect(peerOwner, 'Seeded peer test merchant owner must exist').toBeTruthy();

    await expect(page.getByText(MERCHANT_EMAIL)).toBeVisible();
    await expect(page.getByText(PEER_EMAIL)).toBeVisible();
    await expect(page.getByText(/Primary Owner|Secondary Owner/i)).toHaveCount(0);

    // C-02: Real invitation creation with fresh TOTP.
    const uniqueInviteEmail = `rf17-live-${Date.now()}@cedar.test`;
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

    // C-03: Real resend (fresh TOTP) and revoke (no TOTP), verified via fresh GET API read.
    const resendTotp = await reserveFreshTotpCode();
    const resendResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owner-invitations/${createdInv.id}/resend`,
      {
        headers: { 'X-CSRF': '1' },
        data: { twoFactorCode: resendTotp },
      },
    );
    expect(resendResp.status()).toBe(200);
    const resentInv = (await resendResp.json()) as { id: string; status: string; expiresAtUtc: string };
    assertNoSensitiveKeys(resentInv, 'POST resend invitation');
    expect(new Date(resentInv.expiresAtUtc).getTime()).toBeGreaterThanOrEqual(
      new Date(createdInv.expiresAtUtc).getTime(),
    );

    const revokeResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owner-invitations/${createdInv.id}/revoke`,
      { headers: { 'X-CSRF': '1' } },
    );
    expect(revokeResp.status()).toBe(204);

    const freshInvListResp = await page.request.get(`/api/stores/${STORE_SLUG}/merchant/owner-invitations`);
    expect(freshInvListResp.status()).toBe(200);
    const freshInvList = (await freshInvListResp.json()) as Array<{ id: string; status: string }>;
    assertNoSensitiveKeys(freshInvList, 'GET owner-invitations after revoke');
    expect(freshInvList.find(i => i.id === createdInv.id)?.status).toBe('Revoked');

    // C-04: Real peer owner deactivate & reactivate, verified via fresh GET API reads.
    const deactivateTotp = await reserveFreshTotpCode();
    const deactivateResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owners/${peerOwner!.userId}/deactivate`,
      {
        headers: { 'X-CSRF': '1' },
        data: { twoFactorCode: deactivateTotp, reason: 'RF-17 live E2E verification' },
      },
    );
    expect(deactivateResp.status()).toBe(204);

    try {
      const afterDeactivate = (await (await page.request.get(`/api/stores/${STORE_SLUG}/merchant/owners`)).json()) as Array<{ userId: string; isActive: boolean }>;
      expect(afterDeactivate.find(o => o.userId === peerOwner!.userId)?.isActive).toBe(false);
    } finally {
      const reactivateTotp = await reserveFreshTotpCode();
      const reactivateResp = await page.request.post(
        `/api/stores/${STORE_SLUG}/merchant/owners/${peerOwner!.userId}/reactivate`,
        {
          headers: { 'X-CSRF': '1' },
          data: { twoFactorCode: reactivateTotp, reason: 'RF-17 live E2E restore' },
        },
      );
      expect(reactivateResp.status()).toBe(204);
    }

    const afterReactivate = (await (await page.request.get(`/api/stores/${STORE_SLUG}/merchant/owners`)).json()) as Array<{ userId: string; isActive: boolean }>;
    expect(afterReactivate.find(o => o.userId === peerOwner!.userId)?.isActive).toBe(true);

    // C-05: Server-side self-deactivation conflict guard verified directly via API.
    const selfTotp = await reserveFreshTotpCode();
    const selfDeactivateResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/owners/${currentOwner!.userId}/deactivate`,
      {
        headers: { 'X-CSRF': '1' },
        data: { twoFactorCode: selfTotp, reason: 'RF-17 self check' },
      },
    );
    expect(selfDeactivateResp.status()).toBe(409);
    const selfProblem = (await selfDeactivateResp.json()) as { code?: string };
    expect(selfProblem.code).toBe('self_deactivation_blocked');

    // C-06: Real cross-store tenant isolation check (Store A session -> Store B resources).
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
