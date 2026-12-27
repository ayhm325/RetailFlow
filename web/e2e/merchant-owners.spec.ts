import { expect, test, type Page } from '@playwright/test';

const STORE_A = 'store-a';
const STORE_B = 'store-b';
const OWNER_1_ID = '11111111-1111-1111-1111-111111111111';
const OWNER_2_ID = '22222222-2222-2222-2222-222222222222';
const OWNER_B_ID = '33333333-3333-3333-3333-333333333333';
const RAW_SECRET_SENTINEL = 'RF_RAW_TOKEN_MUST_NOT_LEAK_9f8e7d6c';

function makeStoreSummary(slug: string, name: string) {
  return {
    storeName: name,
    storeSlug: slug,
    storeType: 1,
    currencyCode: 'JOD',
    logoUrl: null,
    primaryColor: null,
    contactEmail: null,
    contactPhone: null,
    deliveryEnabled: true,
    pickupEnabled: false,
    publicAddress: null,
  };
}

function makeUser(slug: string) {
  return {
    userId: slug === STORE_A ? OWNER_1_ID : OWNER_B_ID,
    storeId: slug === STORE_A ? 'aaaa1111-1111-1111-1111-111111111111' : 'bbbb2222-2222-2222-2222-222222222222',
    email: slug === STORE_A ? 'owner1@store-a.test' : 'ownerb@store-b.test',
    displayName: slug === STORE_A ? 'Store A Owner 1' : 'Store B Owner',
    role: 'MerchantOwner',
  };
}

async function attachLeakMonitors(page: Page) {
  const consoleMessages: string[] = [];
  const pageErrors: string[] = [];

  page.on('console', msg => {
    consoleMessages.push(msg.text());
  });
  page.on('pageerror', err => {
    pageErrors.push(err.message);
  });

  return {
    assertClean: async () => {
      expect(pageErrors, `Page errors detected: ${pageErrors.join('; ')}`).toEqual([]);
      const leakedInConsole = consoleMessages.filter(m => m.includes(RAW_SECRET_SENTINEL));
      expect(leakedInConsole, 'Raw invitation token leaked in console logs').toEqual([]);
      expect(page.url()).not.toContain(RAW_SECRET_SENTINEL);
      expect(await page.content()).not.toContain(RAW_SECRET_SENTINEL);
    },
  };
}

test.describe('Merchant Owners Management E2E (Mocked API Browser Flow)', () => {
  test('renders owners & invitations, enforces equal-owner UI, validates fresh TOTP, handles invite/resend/revoke/deactivate/reactivate, and leaks no tokens', async ({ page }) => {
    const monitors = await attachLeakMonitors(page);

    let owners = [
      {
        userId: OWNER_1_ID,
        displayName: 'Store A Owner 1',
        email: 'owner1@store-a.test',
        role: 'MerchantOwner',
        isActive: true,
        emailConfirmed: true,
        mfaEnrollmentStatus: 'Enrolled',
        createdAtUtc: '2026-12-01T10:00:00Z',
      },
      {
        userId: OWNER_2_ID,
        displayName: 'Store A Owner 2',
        email: 'owner2@store-a.test',
        role: 'MerchantOwner',
        isActive: true,
        emailConfirmed: true,
        mfaEnrollmentStatus: 'Enrolled',
        createdAtUtc: '2026-12-02T10:00:00Z',
      },
    ];
    let invitations: Array<Record<string, unknown>> = [
      {
        id: 'inv-1',
        storeId: 'aaaa1111-1111-1111-1111-111111111111',
        intendedEmail: 'pending@store-a.test',
        role: 'MerchantOwner',
        status: 'Pending',
        invitedByUserId: OWNER_1_ID,
        protectedDeliveryToken: RAW_SECRET_SENTINEL,
        createdAtUtc: '2026-12-10T10:00:00Z',
        expiresAtUtc: '2026-12-17T10:00:00Z',
      },
    ];
    let inviteCalls = 0;
    let resendCalls = 0;
    let revokeCalls = 0;

    await page.route(`**/api/stores/${STORE_A}**`, async route => {
      const url = route.request().url();
      const method = route.request().method();

      if (url.endsWith(`/api/stores/${STORE_A}`) && method === 'GET') {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeStoreSummary(STORE_A, 'Store A')) });
        return;
      }
      if (url.endsWith('/auth/me')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeUser(STORE_A)) });
        return;
      }
      if (url.endsWith('/merchant/owners') && method === 'GET') {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(owners) });
        return;
      }
      if (url.endsWith('/merchant/owner-invitations') && method === 'GET') {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(invitations) });
        return;
      }
      if (url.endsWith('/merchant/owner-invitations') && method === 'POST') {
        inviteCalls++;
        const payload = JSON.parse(route.request().postData() ?? '{}') as { email: string; twoFactorCode: string };
        expect(payload.twoFactorCode).toBe('112233');
        invitations = [
          ...invitations,
          {
            id: 'inv-2',
            storeId: 'aaaa1111-1111-1111-1111-111111111111',
            intendedEmail: payload.email,
            role: 'MerchantOwner',
            status: 'Pending',
            invitedByUserId: OWNER_1_ID,
            createdAtUtc: '2026-12-26T10:00:00Z',
            expiresAtUtc: '2027-01-02T10:00:00Z',
          },
        ];
        await route.fulfill({
          status: 201,
          contentType: 'application/json',
          body: JSON.stringify(invitations[invitations.length - 1]),
        });
        return;
      }
      if (url.endsWith('/merchant/owner-invitations/inv-1/resend') && method === 'POST') {
        resendCalls++;
        const payload = JSON.parse(route.request().postData() ?? '{}') as { twoFactorCode: string };
        expect(payload.twoFactorCode).toBe('223344');
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(invitations[0]) });
        return;
      }
      if (url.endsWith('/merchant/owner-invitations/inv-1/revoke') && method === 'POST') {
        revokeCalls++;
        invitations = invitations.map(inv => (inv.id === 'inv-1' ? { ...inv, status: 'Revoked' } : inv));
        await route.fulfill({ status: 204 });
        return;
      }
      if (url.endsWith(`/merchant/owners/${OWNER_2_ID}/deactivate`) && method === 'POST') {
        owners = owners.map(o => (o.userId === OWNER_2_ID ? { ...o, isActive: false } : o));
        await route.fulfill({ status: 204 });
        return;
      }
      if (url.endsWith(`/merchant/owners/${OWNER_2_ID}/reactivate`) && method === 'POST') {
        owners = owners.map(o => (o.userId === OWNER_2_ID ? { ...o, isActive: true } : o));
        await route.fulfill({ status: 204 });
        return;
      }
      if (url.includes('/catalog/categories')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ categories: [] }) });
        return;
      }
      if (url.includes('/brands') || url.includes('/notifications')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
        return;
      }
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ items: [], unreadCount: 0 }) });
    });

    await page.goto(`/s/${STORE_A}/merchant/owners`);

    // 1. Authorized owner sees both equal owners and pending invitation (no Primary/Secondary hierarchy).
    await expect(page.getByText('Store A Owner 1')).toBeVisible();
    await expect(page.getByText('Store A Owner 2')).toBeVisible();
    await expect(page.getByText('pending@store-a.test')).toBeVisible();
    await expect(page.getByText(/Primary Owner|Secondary Owner/i)).toHaveCount(0);

    // 2. Invite without fresh TOTP is rejected client-side and sends no POST request.
    await page.locator('#ownerInviteEmail').fill('new-co-owner@store-a.test');
    await page.locator('form button[type="submit"]').click();
    await expect(page.getByRole('alert')).toBeVisible();
    expect(inviteCalls).toBe(0);

    // 3. Invite with fresh TOTP succeeds, refreshes UI, and clears TOTP input.
    await page.locator('#ownerTotpCode').fill('112233');
    await page.locator('form button[type="submit"]').click();
    await expect(page.getByText('new-co-owner@store-a.test')).toBeVisible();
    await expect(page.locator('#ownerTotpCode')).toHaveValue('');
    expect(inviteCalls).toBe(1);

    // 4. Resend invitation with fresh TOTP succeeds.
    await page.locator('#ownerTotpCode').fill('223344');
    await page.getByRole('button', { name: /Resend|إعادة إرسال/ }).first().click();
    await expect(page.getByRole('status')).toBeVisible();
    expect(resendCalls).toBe(1);

    // 5. Revoke invitation works without requiring TOTP.
    await expect(page.locator('#ownerTotpCode')).toHaveValue('');
    await page.getByRole('button', { name: /Revoke|إلغاء/ }).first().click();
    await expect(page.getByText('Revoked')).toBeVisible();
    expect(revokeCalls).toBe(1);

    // 6. Deactivate & reactivate peer owner with fresh TOTP.
    await page.locator('#ownerTotpCode').fill('334455');
    const deactivateButtons = page.getByRole('button', { name: /Deactivate|تعطيل/ });
    await expect(deactivateButtons.nth(0)).toBeDisabled(); // Self deactivation disabled
    await deactivateButtons.nth(1).click();
    await expect(page.getByRole('button', { name: /Reactivate|إعادة تفعيل/ })).toBeVisible();

    await page.locator('#ownerTotpCode').fill('445566');
    await page.getByRole('button', { name: /Reactivate|إعادة تفعيل/ }).click();
    await expect(page.getByRole('button', { name: /Reactivate|إعادة تفعيل/ })).toHaveCount(0);

    await monitors.assertClean();
  });

  test('displays API failure and last-active-owner 409 error clearly', async ({ page }) => {
    const monitors = await attachLeakMonitors(page);
    let failInitial = true;

    await page.route(`**/api/stores/${STORE_A}**`, async route => {
      const url = route.request().url();
      const method = route.request().method();

      if (url.endsWith(`/api/stores/${STORE_A}`) && method === 'GET') {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeStoreSummary(STORE_A, 'Store A')) });
        return;
      }
      if (url.endsWith('/auth/me')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeUser(STORE_A)) });
        return;
      }
      if (url.endsWith('/merchant/owners') && method === 'GET') {
        if (failInitial) {
          await route.fulfill({
            status: 500,
            contentType: 'application/problem+json',
            body: JSON.stringify({ status: 500, title: 'Owners service unavailable', detail: 'Owners service unavailable' }),
          });
          return;
        }
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify([
            {
              userId: OWNER_2_ID,
              displayName: 'Only Active Peer',
              email: 'only@store-a.test',
              role: 'MerchantOwner',
              isActive: true,
              emailConfirmed: true,
              mfaEnrollmentStatus: 'Enrolled',
              createdAtUtc: '2026-12-01T10:00:00Z',
            },
          ]),
        });
        return;
      }
      if (url.endsWith('/merchant/owner-invitations') && method === 'GET') {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
        return;
      }
      if (url.endsWith(`/merchant/owners/${OWNER_2_ID}/deactivate`) && method === 'POST') {
        await route.fulfill({
          status: 409,
          contentType: 'application/problem+json',
          body: JSON.stringify({
            status: 409,
            code: 'last_active_owner_blocked',
            title: 'Last Active Owner Protected',
            detail: 'An Active store must retain at least one active MerchantOwner account.',
          }),
        });
        return;
      }
      if (url.includes('/catalog/categories')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ categories: [] }) });
        return;
      }
      if (url.includes('/brands') || url.includes('/notifications')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
        return;
      }
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ items: [], unreadCount: 0 }) });
    });

    await page.goto(`/s/${STORE_A}/merchant/owners`);
    await expect(page.getByRole('alert')).toBeVisible();

    failInitial = false;
    await page.getByRole('button', { name: /Refresh|تحديث/ }).click();
    await expect(page.getByText('Only Active Peer')).toBeVisible();

    await page.locator('#ownerTotpCode').fill('556677');
    await page.getByRole('button', { name: /Deactivate|تعطيل/ }).click();
    await expect(page.getByRole('alert')).toContainText(
      /لا يمكن تعطيل آخر مالك نشط للمتجر|at least one active owner/i
    );

    await monitors.assertClean();
  });

  test('does not expose Store A owners or invitations after navigating to Store B', async ({ page }) => {
    const monitors = await attachLeakMonitors(page);

    for (const slug of [STORE_A, STORE_B]) {
      await page.route(`**/api/stores/${slug}**`, async route => {
        const url = route.request().url();
        const method = route.request().method();

        if (url.endsWith(`/api/stores/${slug}`) && method === 'GET') {
          await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeStoreSummary(slug, slug === STORE_A ? 'Store A' : 'Store B')) });
          return;
        }
        if (url.endsWith('/auth/me')) {
          await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(makeUser(slug)) });
          return;
        }
        if (url.endsWith('/merchant/owners') && method === 'GET') {
          await route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify([
              {
                userId: slug === STORE_A ? OWNER_1_ID : OWNER_B_ID,
                displayName: slug === STORE_A ? 'Store A Confidential Owner' : 'Store B Isolated Owner',
                email: slug === STORE_A ? 'secret-a@store-a.test' : 'ownerb@store-b.test',
                role: 'MerchantOwner',
                isActive: true,
                emailConfirmed: true,
                mfaEnrollmentStatus: 'Enrolled',
                createdAtUtc: '2026-12-01T10:00:00Z',
              },
            ]),
          });
          return;
        }
        if (url.endsWith('/merchant/owner-invitations') && method === 'GET') {
          await route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify(
              slug === STORE_A
                ? [
                    {
                      id: 'inv-a',
                      storeId: 'aaaa1111-1111-1111-1111-111111111111',
                      intendedEmail: 'private-inv-a@store-a.test',
                      role: 'MerchantOwner',
                      status: 'Pending',
                      invitedByUserId: OWNER_1_ID,
                      createdAtUtc: '2026-12-01T10:00:00Z',
                      expiresAtUtc: '2026-12-08T10:00:00Z',
                    },
                  ]
                : [],
            ),
          });
          return;
        }
        if (url.includes('/catalog/categories')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ categories: [] }) });
        return;
      }
      if (url.includes('/brands') || url.includes('/notifications')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify([]) });
        return;
      }
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ items: [], unreadCount: 0 }) });
      });
    }

    await page.goto(`/s/${STORE_A}/merchant/owners`);
    await expect(page.getByText('Store A Confidential Owner')).toBeVisible();
    await expect(page.getByText('private-inv-a@store-a.test')).toBeVisible();

    await page.goto(`/s/${STORE_B}/merchant/owners`);
    await expect(page.getByText('Store B Isolated Owner')).toBeVisible();
    await expect(page.getByText('Store A Confidential Owner')).toHaveCount(0);
    await expect(page.getByText('private-inv-a@store-a.test')).toHaveCount(0);

    await monitors.assertClean();
  });
});
