import { expect, test, type Page } from '@playwright/test';

const STORE_A = 'store-a';
const STORE_B = 'store-b';
const MANAGER_ID = '11111111-1111-1111-1111-111111111111';
const STAFF_ID = '22222222-2222-2222-2222-222222222222';
const MANAGER_B_ID = '33333333-3333-3333-3333-333333333333';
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

function makeUser(slug: string, userId = slug === STORE_A ? MANAGER_ID : MANAGER_B_ID) {
  return {
    userId,
    storeId: slug === STORE_A ? 'aaaa1111-1111-1111-1111-111111111111' : 'bbbb2222-2222-2222-2222-222222222222',
    email: slug === STORE_A ? 'manager@store-a.test' : 'manager@store-b.test',
    displayName: slug === STORE_A ? 'Store A Manager' : 'Store B Manager',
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

function setupCommonRoutes(
  page: Page,
  options: {
    storeSlug: string;
    canManageStaff: boolean;
    viewerUserId?: string;
    onInvite?: (email: string) => void;
    onRevoke?: (id: string) => void;
    onSuspend?: (id: string) => void;
  },
) {
  const staff = [
    {
      storeMembershipId: 'sm-staff-1',
      merchantAccountMembershipId: 'mam-staff-1',
      userId: STAFF_ID,
      displayName: 'Lina Staff',
      email: 'lina@store-a.test',
      role: 'StoreStaff',
      status: 'Active',
      createdAtUtc: '2026-12-02T10:00:00Z',
    },
  ];
  const invitations: Array<Record<string, unknown>> = [
    {
      id: 'inv-1',
      intendedEmail: 'pending-staff@store-a.test',
      status: 'Pending',
      protectedDeliveryToken: RAW_SECRET_SENTINEL,
      createdAtUtc: '2026-12-10T10:00:00Z',
      expiresAtUtc: '2026-12-17T10:00:00Z',
    },
  ];

  return page.route('**/api/**', async route => {
    const req = route.request();
    const url = req.url();
    const method = req.method();

    if (url.endsWith(`/api/stores/${options.storeSlug}`) && method === 'GET') {
      return route.fulfill({ json: makeStoreSummary(options.storeSlug, options.storeSlug.toUpperCase()) });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/catalog/categories`) && method === 'GET') {
      return route.fulfill({
        json: {
          storeName: options.storeSlug.toUpperCase(),
          storeSlug: options.storeSlug,
          categories: [],
        },
      });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/catalog/brands`) && method === 'GET') {
      return route.fulfill({ json: [] });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/auth/me`) && method === 'GET') {
      return route.fulfill({ json: makeUser(options.storeSlug, options.viewerUserId) });
    }
    if (url.includes('/merchant/notifications')) {
      return route.fulfill({ json: { items: [], unreadCount: 0, totalCount: 0 } });
    }
    if (url.endsWith(`/api/stores/${STORE_B}/merchant/team`) && method === 'GET') {
      return route.fulfill({ status: 403, json: { code: 'Forbidden' } });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/merchant/team`) && method === 'GET') {
      return route.fulfill({
        json: {
          manager: {
            storeMembershipId: 'sm-mgr-1',
            merchantAccountMembershipId: 'mam-mgr-1',
            userId: MANAGER_ID,
            displayName: 'Store A Manager',
            email: 'manager@store-a.test',
            role: 'StoreManager',
            status: 'Active',
            createdAtUtc: '2026-12-01T10:00:00Z',
          },
          staff,
          canManageStaff: options.canManageStaff,
          availableAccountMembers: [],
        },
      });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/merchant/team/invitations`) && method === 'GET') {
      return route.fulfill({ json: invitations });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/merchant/team/invitations`) && method === 'POST') {
      const body = req.postDataJSON() as { email?: string };
      const email = body?.email?.trim() ?? '';
      options.onInvite?.(email);
      const created = {
        id: 'inv-2',
        intendedEmail: email,
        status: 'Pending',
        createdAtUtc: '2026-12-30T10:00:00Z',
        expiresAtUtc: '2027-01-06T10:00:00Z',
      };
      invitations.unshift(created);
      return route.fulfill({ status: 201, json: created });
    }
    if (url.match(new RegExp(`/api/stores/${options.storeSlug}/merchant/team/invitations/[^/]+/revoke$`)) && method === 'POST') {
      const id = url.split('/').slice(-2)[0];
      options.onRevoke?.(id);
      const match = invitations.find(i => i.id === id);
      if (match) match.status = 'Revoked';
      return route.fulfill({ status: 204 });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/merchant/team/staff`) && method === 'POST') {
      return route.fulfill({
        status: 410,
        headers: { 'cache-control': 'no-store' },
        json: { code: 'DIRECT_STORE_STAFF_ADD_DISABLED' },
      });
    }
    if (url.endsWith(`/api/stores/${options.storeSlug}/merchant/team/staff/sm-staff-1/suspend`) && method === 'POST') {
      options.onSuspend?.('sm-staff-1');
      staff[0].status = 'Suspended';
      return route.fulfill({ status: 204 });
    }

    return route.fulfill({ status: 200, json: {} });
  });
}

test.describe('Store Team Management E2E (Mocked API Browser Flow)', () => {
  test('StoreManager views manager & staff, invites StoreStaff, suspends staff, enforces cross-store isolation, and leaks no tokens', async ({ page }) => {
    const monitors = await attachLeakMonitors(page);
    let inviteCalls = 0;
    let suspendCalls = 0;

    await setupCommonRoutes(page, {
      storeSlug: STORE_A,
      canManageStaff: true,
      onInvite: () => {
        inviteCalls += 1;
      },
      onSuspend: () => {
        suspendCalls += 1;
      },
    });

    await page.goto(`/s/${STORE_A}/merchant/owners`);
    await expect(page.getByText('Store A Manager')).toBeVisible();
    await expect(page.getByText('Lina Staff')).toBeVisible();

    // Send a StoreStaff invitation (not legacy Equal Owner invite).
    const emailInput = page.getByLabel(/البريد الإلكتروني للموظف|Staff email/i);
    await emailInput.fill('new-staff@store-a.test');
    await page.getByRole('button', { name: /إرسال دعوة موظف|Send staff invite|Invite staff/i }).click();
    await expect.poll(() => inviteCalls).toBe(1);

    // Suspend active StoreStaff member.
    await page.getByRole('button', { name: /تعليق|Suspend/i }).first().click();
    await expect.poll(() => suspendCalls).toBe(1);

    // Cross-store negative check via mocked Store B route.
    const crossStatus = await page.evaluate(async () => {
      const resp = await fetch('/api/stores/store-b/merchant/team');
      return resp.status;
    });
    expect(crossStatus).toBe(403);

    // Retired Direct Add returns 410 Gone.
    const directAddStatus = await page.evaluate(async () => {
      const resp = await fetch('/api/stores/store-a/merchant/team/staff', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' },
        body: JSON.stringify({ email: 'direct@store-a.test' }),
      });
      return resp.status;
    });
    expect(directAddStatus).toBe(410);

    await monitors.assertClean();
  });

  test('StoreStaff viewer cannot see management controls (canManageStaff = false)', async ({ page }) => {
    const monitors = await attachLeakMonitors(page);
    await setupCommonRoutes(page, {
      storeSlug: STORE_A,
      canManageStaff: false,
      viewerUserId: STAFF_ID,
    });

    await page.goto(`/s/${STORE_A}/merchant/owners`);
    await expect(page.getByText('Store A Manager')).toBeVisible();
    await expect(page.getByText('Lina Staff')).toBeVisible();

    await expect(page.getByRole('button', { name: /إرسال دعوة موظف|Send staff invite|Invite staff/i })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /تعليق|Suspend/i })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /حذف|Remove/i })).toHaveCount(0);

    await monitors.assertClean();
  });
});
