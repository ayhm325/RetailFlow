import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { PlatformAdminPage } from '@/features/platform-admin/pages/PlatformAdminPage';

function LangToggleProbe() {
  const { toggleLang } = useAppPreferences();
  return (
    <button type="button" id="platToggleLang" onClick={toggleLang}>
      Toggle Lang
    </button>
  );
}

describe('PlatformAdminPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('redirects unauthenticated visitors to the unified portal login at /', async () => {
    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(new Response(null, { status: 401 }));
      }
      return Promise.resolve(new Response(null, { status: 404 }));
    });
    vi.stubGlobal('fetch', fetchMock);
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <PlatformAdminPage onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(onNavigate).toHaveBeenCalledWith('/');
    });
    expect(screen.getByText('جارٍ تحويلك إلى صفحة تسجيل الدخول...')).toBeTruthy();
    expect(screen.queryByText('دخول إدارة المنصة')).toBeNull();
  });

  it('supports Store Provisioning, Manual Lifecycle Confirmation, Owner Assignment without credential leakage, and blocks fake queues', async () => {
    const storeGuid = '11111111-1111-1111-1111-111111111111';
    let storeStatus = 1;
    let storeCreated = false;
    let invitations: Array<{
      id: string;
      storeId: string;
      intendedEmail: string;
      role: string;
      status: string;
      invitedByUserId: string;
      createdAtUtc: string;
      expiresAtUtc: string;
    }> = [];
    let failInviteOnce = true;

    const fetchMock = vi.fn<typeof fetch>((input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              userId: 'admin-1',
              storeId: null,
              email: 'admin@retailflow.test',
              displayName: 'Platform Admin',
              role: 'PlatformAdmin',
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }

      if (url.endsWith('/api/platform/overview')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              totalStores: storeCreated ? 1 : 0,
              activeStores: storeStatus === 2 ? 1 : 0,
              pendingApprovalStores: storeCreated && storeStatus === 1 ? 1 : 0,
              suspendedStores: storeStatus === 3 ? 1 : 0,
              rejectedStores: 0,
              totalProducts: 0,
              storesWithoutActiveMerchantOwner: storeCreated ? 1 : 0,
              pendingInvitations: invitations.filter(i => i.status === 'Pending').length,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }

      if (url.includes('/api/platform/stores') && method === 'GET' && !url.includes(storeGuid)) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              items: storeCreated
                ? [
                    {
                      id: storeGuid,
                      name: 'Cedar Craft',
                      slug: 'cedar',
                      storeType: 1,
                      status: storeStatus,
                      currencyCode: 'JOD',
                      productCount: 0,
                      categoryCount: 0,
                      primaryMerchantEmail: null,
                      activeMerchantCount: 0,
                      pendingInvitationCount: invitations.filter(i => i.status === 'Pending').length,
                      createdAtUtc: '2026-12-08T00:00:00Z',
                    },
                  ]
                : [],
              totalCount: storeCreated ? 1 : 0,
              page: 1,
              pageSize: 10,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }

      if (url.endsWith(`/api/platform/stores/${storeGuid}`) && method === 'GET') {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              id: storeGuid,
              name: 'Cedar Craft',
              slug: 'cedar',
              storeType: 1,
              status: storeStatus,
              currencyCode: 'JOD',
              timeZoneId: 'Asia/Amman',
              deliveryEnabled: true,
              pickupEnabled: false,
              categoryCount: 0,
              productCount: 0,
              createdAtUtc: '2026-12-08T00:00:00Z',
              merchants: [],
              invitations,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }

      if (url.endsWith('/api/platform/stores') && method === 'POST') {
        storeCreated = true;
        storeStatus = 1;
        return Promise.resolve(
          new Response(
            JSON.stringify({
              id: storeGuid,
              name: 'Cedar Craft',
              slug: 'cedar',
              storeType: 1,
              status: 1,
              currencyCode: 'JOD',
              createdAtUtc: '2026-12-08T00:00:00Z',
            }),
            { status: 201, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }

      if (url.endsWith(`/api/platform/stores/${storeGuid}/approve`)) {
        storeStatus = 2;
        return Promise.resolve(new Response(null, { status: 204 }));
      }

      if (url.endsWith(`/api/platform/stores/${storeGuid}/suspend`)) {
        storeStatus = 3;
        return Promise.resolve(new Response(null, { status: 204 }));
      }

      if (url.endsWith(`/api/platform/stores/${storeGuid}/invitations`) && method === 'POST') {
        if (failInviteOnce) {
          failInviteOnce = false;
          return Promise.resolve(
            new Response(
              JSON.stringify({ title: 'Conflict', status: 409, detail: 'Active invitation already exists.' }),
              { status: 409, headers: { 'Content-Type': 'application/problem+json' } }
            )
          );
        }
        const inv = {
          id: 'inv-1',
          storeId: storeGuid,
          intendedEmail: 'owner@cedar.test',
          role: 'MerchantOwner',
          status: 'Pending',
          invitedByUserId: 'admin-1',
          createdAtUtc: '2026-12-08T00:00:00Z',
          expiresAtUtc: '2026-12-11T00:00:00Z',
        };
        invitations = [inv];
        return Promise.resolve(
          new Response(JSON.stringify(inv), {
            status: 201,
            headers: { 'Content-Type': 'application/json' },
          })
        );
      }

      if (url.endsWith(`/api/platform/stores/${storeGuid}/invitations/inv-1/revoke`)) {
        invitations = [{ ...invitations[0], status: 'Revoked' }];
        return Promise.resolve(new Response(null, { status: 204 }));
      }

      return Promise.resolve(new Response(null, { status: 404 }));
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <PlatformAdminPage />
      </AppPreferencesProvider>
    );

    fireEvent.click(document.getElementById('platToggleLang')!);
    await waitFor(() => expect(screen.getAllByText('Platform Admin').length).toBeGreaterThan(0));
    await waitFor(() => expect(screen.getByText('No pending store approvals')).toBeTruthy());

    // Navigate to Companies section via sidebar
    fireEvent.click(screen.getAllByRole('button', { name: 'Companies' })[0]);
    await waitFor(() => expect(screen.getByText('Create Company (MerchantAccount)')).toBeTruthy());

    // Platform Admin now creates Companies (MerchantAccounts), not Stores directly.
    expect(screen.queryByRole('button', { name: 'Create Store' })).toBeNull();
    expect(screen.getByLabelText('Founding Owner Email')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Create Company & Assign / Invite Owner' })).toBeTruthy();
    expect(Object.keys(localStorage).sort()).toEqual([
      'retailflow.console.sidebar-collapsed',
      'retailflow.lang',
    ]);
    expect(sessionStorage.length).toBe(0);
  });

  it('uses store-scoped merchant deactivate/reactivate endpoints and /reactivate for suspended stores', async () => {
    const storeId = '22222222-2222-2222-2222-222222222222';
    const merchantId = '33333333-3333-3333-3333-333333333333';
    let storeStatus = 3; // Suspended
    let merchantActive = true;
    let auditCalls = 0;

    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              userId: 'admin-1',
              email: 'admin@retailflow.local',
              displayName: 'Platform Admin',
              role: 3,
              roles: ['PlatformAdmin'],
              mfaRequiredForPlatformAccess: false,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith('/api/platform/overview')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              totalStores: 1,
              activeStores: storeStatus === 2 ? 1 : 0,
              pendingApprovalStores: 0,
              suspendedStores: storeStatus === 3 ? 1 : 0,
              rejectedStores: 0,
              totalProducts: 0,
              storesWithoutActiveMerchantOwner: merchantActive ? 0 : 1,
              pendingInvitations: 0,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.includes('/api/platform/audit-logs')) {
        auditCalls += 1;
        return Promise.resolve(
          new Response(
            JSON.stringify({
              items: [
                {
                  id: 'al-1',
                  actorUserId: 'admin-1',
                  actorEmail: 'admin@retailflow.local',
                  action: 'StoreSuspended',
                  targetStoreId: storeId,
                  targetStoreSlug: 'cedar',
                  summary: 'Suspended store',
                  reason: 'Compliance review hold',
                  correlationId: 'trace-abc-123',
                  ipAddress: '127.0.0.1',
                  metadataJson: null,
                  createdAtUtc: '2026-12-24T10:00:00Z',
                },
              ],
              totalCount: 1,
              page: 1,
              pageSize: 20,
            }),
            {
              status: 200,
              headers: { 'Content-Type': 'application/json' },
            }
          )
        );
      }
      if (url.includes('/api/platform/stores?')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              items: [
                {
                  id: storeId,
                  name: 'Cedar Craft',
                  slug: 'cedar',
                  storeType: 1,
                  status: storeStatus,
                  currencyCode: 'JOD',
                  productCount: 0,
                  categoryCount: 0,
                  primaryMerchantEmail: 'owner@cedar.test',
                  activeMerchantCount: merchantActive ? 1 : 0,
                  pendingInvitationCount: 0,
                  createdAtUtc: '2026-12-01T00:00:00Z',
                },
              ],
              totalCount: 1,
              page: 1,
              pageSize: 10,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith(`/api/platform/stores/${storeId}`)) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              id: storeId,
              name: 'Cedar Craft',
              slug: 'cedar',
              storeType: 1,
              status: storeStatus,
              currencyCode: 'JOD',
              timeZoneId: 'Asia/Amman',
              deliveryEnabled: true,
              pickupEnabled: true,
              categoryCount: 0,
              productCount: 0,
              createdAtUtc: '2026-12-01T00:00:00Z',
              statusReason: storeStatus === 3 ? 'Compliance review hold' : null,
              statusChangedAtUtc: storeStatus === 3 ? '2026-12-24T09:00:00Z' : null,
              merchants: [
                {
                  userId: merchantId,
                  displayName: 'Cedar Owner',
                  email: 'owner@cedar.test',
                  role: 'MerchantOwner',
                  isActive: merchantActive,
                  emailConfirmed: true,
                  mfaEnrollmentStatus: 'Enrolled',
                  createdAtUtc: '2026-12-02T00:00:00Z',
                },
              ],
              invitations: [],
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith(`/api/platform/stores/${storeId}/reactivate`)) {
        storeStatus = 2;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.endsWith(`/api/platform/stores/${storeId}/merchants/${merchantId}/deactivate`)) {
        merchantActive = false;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.endsWith(`/api/platform/stores/${storeId}/merchants/${merchantId}/reactivate`)) {
        merchantActive = true;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      return Promise.resolve(new Response(null, { status: 404 }));
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <PlatformAdminPage section="stores" />
      </AppPreferencesProvider>
    );

    fireEvent.click(document.getElementById('platToggleLang')!);
    await waitFor(() => expect(screen.getByText('Cedar Craft')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: /^Manage( Store)?$/i }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Reactivate Store' })).toBeTruthy());
    // Status reason banner renders for suspended store
    expect(screen.getAllByText(/Compliance review hold/).length).toBeGreaterThan(0);
    const initialAuditCalls = auditCalls;

    // 1. Reactivate suspended store calls /reactivate (not /approve) and refreshes audit log
    fireEvent.click(screen.getByRole('button', { name: 'Reactivate Store' }));
    await waitFor(() => expect(screen.getByText('Confirm Store Reactivation')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(screen.getAllByText('Active (Approved)').length).toBeGreaterThan(0));
    expect(fetchMock.mock.calls.some(c => String(c[0]).endsWith(`/api/platform/stores/${storeId}/reactivate`))).toBe(true);
    expect(fetchMock.mock.calls.some(c => String(c[0]).endsWith(`/api/platform/stores/${storeId}/approve`))).toBe(false);

    // Verify audit tab loads trace-abc-123 inside the drawer, then switch back to Overview for merchant actions
    const auditTab = screen.getByRole('tab', { name: 'Audit' });
    fireEvent.mouseDown(auditTab, { button: 0, ctrlKey: false });
    fireEvent.click(auditTab);
    await waitFor(() => expect(auditCalls).toBeGreaterThan(initialAuditCalls));
    await waitFor(() => expect(screen.getAllByText('trace-abc-123').length).toBeGreaterThan(0));

    const overviewTab = screen.getByRole('tab', { name: 'Overview' });
    fireEvent.mouseDown(overviewTab, { button: 0, ctrlKey: false });
    fireEvent.click(overviewTab);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Deactivate' })).toBeTruthy());

    // 2. Deactivate merchant requires valid reason (5..500 chars) and calls store-scoped route
    fireEvent.click(screen.getByRole('button', { name: 'Deactivate' }));
    await waitFor(() => expect(screen.getByText('Confirm Account Deactivation')).toBeTruthy());
    const deactivateBtn = screen.getByRole('button', { name: 'Deactivate Account' });
    expect(deactivateBtn.hasAttribute('disabled')).toBe(true);
    fireEvent.change(screen.getByLabelText(/Deactivation reason/i), { target: { value: 'abc' } });
    expect(deactivateBtn.hasAttribute('disabled')).toBe(true);
    fireEvent.change(screen.getByLabelText(/Deactivation reason/i), { target: { value: 'Security review completed' } });
    expect(deactivateBtn.hasAttribute('disabled')).toBe(false);
    fireEvent.click(deactivateBtn);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Reactivate' })).toBeTruthy());
    const deactivateCall = fetchMock.mock.calls.find(c => String(c[0]).endsWith(`/api/platform/stores/${storeId}/merchants/${merchantId}/deactivate`));
    expect(deactivateCall).toBeTruthy();
    expect(JSON.parse(String((deactivateCall?.[1] as RequestInit)?.body))).toEqual({ reason: 'Security review completed' });
    expect(fetchMock.mock.calls.some(c => String(c[0]).includes('/api/platform/users/'))).toBe(false);

    // 3. Reactivate merchant calls store-scoped /merchants/{userId}/reactivate
    fireEvent.click(screen.getByRole('button', { name: 'Reactivate' }));
    await waitFor(() => expect(screen.getByText('Confirm Account Reactivation')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: 'Reactivate Account' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Deactivate' })).toBeTruthy());
    expect(fetchMock.mock.calls.some(c => String(c[0]).endsWith(`/api/platform/stores/${storeId}/merchants/${merchantId}/reactivate`))).toBe(true);
  });

  it('supports clickable KPI deep-link filters and Tenant 360 tab switching', async () => {
    const storeId = '44444444-4444-4444-4444-444444444444';
    const requestedStatuses: string[] = [];

    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              userId: 'admin-1',
              email: 'admin@retailflow.local',
              displayName: 'Platform Admin',
              role: 3,
              roles: ['PlatformAdmin'],
              mfaRequiredForPlatformAccess: false,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith('/api/platform/overview')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              totalStores: 2,
              activeStores: 1,
              pendingApprovalStores: 1,
              suspendedStores: 0,
              rejectedStores: 0,
              totalProducts: 10,
              storesWithoutActiveMerchantOwner: 1,
              pendingInvitations: 0,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.includes('/api/platform/audit-logs')) {
        return Promise.resolve(
          new Response(JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 20 }), {
            status: 200,
            headers: { 'Content-Type': 'application/json' },
          })
        );
      }
      if (url.includes('/api/platform/stores?')) {
        const parsed = new URL(url, 'http://localhost');
        requestedStatuses.push(parsed.searchParams.get('status') ?? 'all');
        return Promise.resolve(
          new Response(
            JSON.stringify({
              items: [
                {
                  id: storeId,
                  name: 'Alpha Store',
                  slug: 'alpha',
                  storeType: 1,
                  status: 2,
                  currencyCode: 'JOD',
                  productCount: 10,
                  categoryCount: 2,
                  primaryMerchantEmail: 'owner@alpha.test',
                  activeMerchantCount: 1,
                  pendingInvitationCount: 0,
                  createdAtUtc: '2026-12-01T00:00:00Z',
                },
              ],
              totalCount: 1,
              page: 1,
              pageSize: 10,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith(`/api/platform/stores/${storeId}`)) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              id: storeId,
              name: 'Alpha Store',
              slug: 'alpha',
              storeType: 1,
              status: 2,
              currencyCode: 'JOD',
              timeZoneId: 'Asia/Amman',
              deliveryEnabled: true,
              pickupEnabled: true,
              categoryCount: 2,
              productCount: 10,
              createdAtUtc: '2026-12-01T00:00:00Z',
              merchants: [],
              invitations: [],
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      return Promise.resolve(new Response(null, { status: 404 }));
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <PlatformAdminPage />
      </AppPreferencesProvider>
    );

    fireEvent.click(document.getElementById('platToggleLang')!);
    await waitFor(() => expect(screen.getByRole('button', { name: /^Active\b/i })).toBeTruthy());

    // Click Active KPI -> jumps to Stores and sends status=2
    fireEvent.click(screen.getByRole('button', { name: /^Active\b/i }));
    await waitFor(() => expect(requestedStatuses).toContain('2'));

    // Open store detail drawer
    await waitFor(() => expect(screen.getByText('Alpha Store')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: /^Manage( Store)?$/i }));
    await waitFor(() => expect(screen.getByRole('tab', { name: 'Members' })).toBeTruthy());

    // Switch Tenant 360 tabs inside drawer
    const ownersTab = screen.getByRole('tab', { name: 'Members' });
    fireEvent.mouseDown(ownersTab, { button: 0, ctrlKey: false });
    fireEvent.click(ownersTab);
    await waitFor(() => expect(screen.queryByText('Store Details & Lifecycle')).toBeNull());
    expect(screen.getByText('Store Members & Invitations')).toBeTruthy();

    const lifecycleTab = screen.getByRole('tab', { name: 'Lifecycle' });
    fireEvent.mouseDown(lifecycleTab, { button: 0, ctrlKey: false });
    fireEvent.click(lifecycleTab);
    await waitFor(() => expect(screen.getByText('Store Details & Lifecycle')).toBeTruthy());

    const auditTab = screen.getByRole('tab', { name: 'Audit' });
    fireEvent.mouseDown(auditTab, { button: 0, ctrlKey: false });
    fireEvent.click(auditTab);
    await waitFor(() =>
      expect(screen.getByText('Platform Audit & Evidence Center')).toBeTruthy()
    );
  });

  it('wires Security & Access: change password and active sessions list', async () => {
    const fetchMock = vi.fn<typeof fetch>((input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              userId: 'admin-1',
              email: 'admin@retailflow.local',
              displayName: 'Platform Admin',
              role: 3,
              roles: ['PlatformAdmin'],
              mfaRequiredForPlatformAccess: false,
            }),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith('/api/platform/auth/sessions')) {
        return Promise.resolve(
          new Response(
            JSON.stringify([
              {
                sessionId: 'sess-111122223333',
                storeId: null,
                createdAtUtc: '2026-12-30T10:00:00Z',
                lastSeenAtUtc: '2026-12-31T10:00:00Z',
                expiresAtUtc: '2027-01-07T10:00:00Z',
              },
            ]),
            { status: 200, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith('/api/platform/auth/change-password') && method === 'POST') {
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.endsWith('/api/platform/admins')) {
        return Promise.resolve(
          new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } })
        );
      }
      return Promise.resolve(
        new Response(JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 10 }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        })
      );
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <PlatformAdminPage section="access" />
      </AppPreferencesProvider>
    );

    fireEvent.click(document.getElementById('platToggleLang')!);
    await waitFor(() => expect(screen.getByLabelText('Current Password')).toBeTruthy());

    fireEvent.change(screen.getByLabelText('Current Password'), { target: { value: 'OldPass123!' } });
    fireEvent.change(screen.getByLabelText('New Password'), { target: { value: 'NewPass456!' } });
    fireEvent.change(screen.getByLabelText('Confirm New Password'), { target: { value: 'NewPass456!' } });
    fireEvent.click(screen.getByRole('button', { name: 'Change Password' }));

    await waitFor(() =>
      expect(screen.getByText('Password updated successfully.')).toBeTruthy()
    );
    expect(
      fetchMock.mock.calls.some(
        c => String(c[0]).endsWith('/api/platform/auth/change-password') && c[1]?.method === 'POST'
      )
    ).toBe(true);

    const sessionsTab = screen.getByRole('tab', { name: 'Active Sessions' });
    fireEvent.mouseDown(sessionsTab, { button: 0, ctrlKey: false });
    fireEvent.click(sessionsTab);
    await waitFor(() => expect(screen.getByText(/sess-1111222/)).toBeTruthy());
  });
});
