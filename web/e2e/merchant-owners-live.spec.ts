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

const ALLOWED_TEAM_MEMBER_DTO_KEYS = new Set([
  'storeMembershipId',
  'merchantAccountMembershipId',
  'userId',
  'displayName',
  'email',
  'role',
  'status',
  'createdAtUtc',
]);
const ALLOWED_TEAM_INVITATION_DTO_KEYS = new Set([
  'id',
  'intendedEmail',
  'status',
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

test.describe('Store Team Management (StoreManager + StoreStaff) — Live Product Host E2E', () => {
  test('T-01..T-07: single active StoreManager, StoreStaff invite/revoke flow, retired direct-add (410), staff suspend/reactivate, cross-store isolation, and DTO sanitization', async ({ page }) => {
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

    // Authenticate as the single active StoreManager through the real Product Host login + MFA flow.
    await page.goto(`/s/${STORE_SLUG}/auth`);
    await page.getByTestId('login-account-type-team').click();
    const loginEmailInput = page.locator('#loginEmail');
    const loginPasswordInput = page.locator('#loginPassword');
    await loginEmailInput.fill(MERCHANT_EMAIL);
    await loginPasswordInput.fill(MERCHANT_PASSWORD);

    const loginRespPromise = page.waitForResponse(
      r => r.url().includes(`/api/stores/${STORE_SLUG}/merchant/auth/login`) && r.request().method() === 'POST',
    );
    await loginEmailInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
    const loginResp = await loginRespPromise;
    expect(loginResp.ok(), `Seeded StoreManager login failed with HTTP ${loginResp.status()}`).toBe(true);

    const mfaInput = page.locator('#verify-totp-0');
    await expect(mfaInput).toBeVisible({ timeout: 15_000 });
    await mfaInput.fill(await reserveFreshTotpCode());

    const verifyRespPromise = page.waitForResponse(
      r => r.url().includes('/auth/mfa/verify') && r.request().method() === 'POST',
    );
    await mfaInput.locator('xpath=ancestor::form[1]').locator('button[type="submit"]').click();
    const verifyResp = await verifyRespPromise;
    expect(verifyResp.ok(), `Seeded StoreManager MFA verification failed with HTTP ${verifyResp.status()}`).toBe(true);

    // T-01 (API): verify single active StoreManager + seeded StoreStaff (ADR-024 / ADR-022).
    const teamResp = await page.request.get(`/api/stores/${STORE_SLUG}/merchant/team`);
    expect(teamResp.status()).toBe(200);
    const team = (await teamResp.json()) as {
      manager: { storeMembershipId: string; userId: string; email: string; role: string; status: string } | null;
      staff: Array<{ storeMembershipId: string; userId: string; email: string; role: string; status: string }>;
      canManageStaff: boolean;
    };
    assertNoSensitiveKeys(team, 'GET team');
    expect(team.canManageStaff).toBe(true);
    expect(team.manager, 'Seeded single active StoreManager must exist').toBeTruthy();
    assertAllowedDtoKeys(team.manager as unknown as Record<string, unknown>, ALLOWED_TEAM_MEMBER_DTO_KEYS, 'GET team.manager');
    expect(team.manager!.email.toLowerCase()).toBe(MERCHANT_EMAIL.toLowerCase());
    expect(team.manager!.role).toBe('StoreManager');
    expect(team.manager!.status).toBe('Active');

    team.staff.forEach((s, i) =>
      assertAllowedDtoKeys(s as unknown as Record<string, unknown>, ALLOWED_TEAM_MEMBER_DTO_KEYS, `GET team.staff[${i}]`),
    );
    const seededStaff = team.staff.find(s => s.email.toLowerCase() === PEER_EMAIL.toLowerCase());
    expect(seededStaff, 'Seeded StoreStaff peer fixture must exist (not a second StoreManager)').toBeTruthy();
    expect(seededStaff!.role).toBe('StoreStaff');
    expect(seededStaff!.status).toBe('Active');

    // T-02 (ADR-024): Direct StoreStaff add endpoint is permanently retired (410 Gone).
    const directAddResp = await page.request.post(`/api/stores/${STORE_SLUG}/merchant/team/staff`, {
      headers: { 'X-CSRF': '1' },
      data: { email: `direct-blocked-${Date.now()}@cedar.test` },
    });
    expect(directAddResp.status()).toBe(410);
    expect(directAddResp.headers()['cache-control'] ?? '').toContain('no-store');
    expect(await directAddResp.text()).toContain('DIRECT_STORE_STAFF_ADD_DISABLED');

    // T-03 (ADR-024): StoreManager invites a new StoreStaff member via invitation workflow, then revokes it.
    const uniqueInviteEmail = `e2e-staff-invite-${Date.now()}@cedar.test`;
    const createInvResp = await page.request.post(`/api/stores/${STORE_SLUG}/merchant/team/invitations`, {
      headers: { 'X-CSRF': '1' },
      data: { email: uniqueInviteEmail },
    });
    expect(createInvResp.status()).toBe(201);
    const createdInv = (await createInvResp.json()) as { id: string; intendedEmail: string; status: string };
    assertNoSensitiveKeys(createdInv, 'POST team/invitations');
    expect(createdInv.intendedEmail.toLowerCase()).toBe(uniqueInviteEmail.toLowerCase());
    expect(createdInv.status).toBe('Pending');

    const invListResp = await page.request.get(`/api/stores/${STORE_SLUG}/merchant/team/invitations`);
    expect(invListResp.status()).toBe(200);
    const invList = (await invListResp.json()) as Array<Record<string, unknown>>;
    assertNoSensitiveKeys(invList, 'GET team/invitations');
    invList.forEach((inv, i) => assertAllowedDtoKeys(inv, ALLOWED_TEAM_INVITATION_DTO_KEYS, `GET team/invitations[${i}]`));
    expect(invList.some(i => String(i.id) === createdInv.id)).toBe(true);

    const revokeResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/team/invitations/${createdInv.id}/revoke`,
      { headers: { 'X-CSRF': '1' } },
    );
    expect(revokeResp.status()).toBe(204);

    // T-04: StoreManager cannot suspend their own StoreManager membership from the staff endpoints.
    const suspendManagerResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/team/staff/${team.manager!.storeMembershipId}/suspend`,
      { headers: { 'X-CSRF': '1' }, data: { reason: 'E2E self-suspend guard check' } },
    );
    expect(suspendManagerResp.status()).toBe(403);
    expect(await suspendManagerResp.text()).toContain('cannot_suspend_store_manager');

    // T-05: Suspend and reactivate seeded StoreStaff membership.
    const suspendStaffResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/team/staff/${seededStaff!.storeMembershipId}/suspend`,
      { headers: { 'X-CSRF': '1' }, data: { reason: 'E2E suspend check' } },
    );
    expect(suspendStaffResp.status()).toBe(204);

    const teamAfterSuspend = (await (await page.request.get(`/api/stores/${STORE_SLUG}/merchant/team`)).json()) as typeof team;
    expect(
      teamAfterSuspend.staff.find(s => s.storeMembershipId === seededStaff!.storeMembershipId)?.status,
    ).toBe('Suspended');

    const reactivateStaffResp = await page.request.post(
      `/api/stores/${STORE_SLUG}/merchant/team/staff/${seededStaff!.storeMembershipId}/reactivate`,
      { headers: { 'X-CSRF': '1' }, data: { reason: 'E2E reactivate check' } },
    );
    expect(reactivateStaffResp.status()).toBe(204);

    const teamAfterReactivate = (await (await page.request.get(`/api/stores/${STORE_SLUG}/merchant/team`)).json()) as typeof team;
    expect(
      teamAfterReactivate.staff.find(s => s.storeMembershipId === seededStaff!.storeMembershipId)?.status,
    ).toBe('Active');

    // T-06: Legacy store-level owner invitation POST remains permanently retired (410 Gone).
    const legacyInviteTotp = await reserveFreshTotpCode();
    const legacyInviteResp = await page.request.post(`/api/stores/${STORE_SLUG}/merchant/owner-invitations`, {
      headers: { 'X-CSRF': '1' },
      data: { email: `legacy-blocked-${Date.now()}@cedar.test`, twoFactorCode: legacyInviteTotp },
    });
    expect(legacyInviteResp.status()).toBe(410);
    expect(legacyInviteResp.headers()['cache-control'] ?? '').toContain('no-store');
    expect(await legacyInviteResp.text()).toContain('LEGACY_MERCHANT_OWNER_INVITATION_DISABLED');

    // T-07: Cross-store tenant isolation (Store A StoreManager -> Store B team/invitations).
    const crossTeamResp = await page.request.get(`/api/stores/${STORE_B_SLUG}/merchant/team`);
    expect([403, 404]).toContain(crossTeamResp.status());
    const crossTeamBody = await crossTeamResp.text();
    expect(crossTeamBody).not.toContain(MERCHANT_EMAIL);
    expect(crossTeamBody).not.toContain(PEER_EMAIL);

    const crossInvResp = await page.request.get(`/api/stores/${STORE_B_SLUG}/merchant/team/invitations`);
    expect([403, 404]).toContain(crossInvResp.status());
    const crossInvBody = await crossInvResp.text();
    expect(crossInvBody).not.toContain(uniqueInviteEmail);

    expect(pageErrors, `Page errors: ${pageErrors.join('; ')}`).toEqual([]);
    expect(consoleErrors, `Console errors: ${consoleErrors.join('; ')}`).toEqual([]);
  });
});
