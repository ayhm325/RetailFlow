import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { MerchantTeamSection } from './MerchantTeamSection';

function mockJson(body: unknown, status = 200) {
  return Promise.resolve(
    new Response(body === undefined ? null : JSON.stringify(body), {
      status,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    }),
  );
}

describe('MerchantTeamSection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows manager, staff, and Add/Remove controls when viewer is StoreManager', async () => {
    const fetchMock = vi.fn<typeof fetch>((input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';
      if (url.endsWith('/api/stores/demo/merchant/team') && method === 'GET') {
        return mockJson({
          manager: {
            storeMembershipId: 'sm-mgr',
            merchantAccountMembershipId: 'mam-mgr',
            userId: 'u-mgr',
            displayName: 'Tariq Manager',
            email: 'manager@demo.test',
            role: 'StoreManager',
            status: 'Active',
            createdAtUtc: '2026-12-01T10:00:00Z',
          },
          staff: [
            {
              storeMembershipId: 'sm-staff-1',
              merchantAccountMembershipId: 'mam-staff-1',
              userId: 'u-staff-1',
              displayName: 'Lina Staff',
              email: 'lina@demo.test',
              role: 'StoreStaff',
              status: 'Active',
              createdAtUtc: '2026-12-02T10:00:00Z',
            },
          ],
          canManageStaff: true,
          availableAccountMembers: [
            {
              merchantAccountMembershipId: 'mam-new-1',
              userId: 'u-new-1',
              displayName: 'Omar Candidate',
              email: 'omar@demo.test',
              accountRole: 'Admin',
            },
          ],
        });
      }
      if (url.endsWith('/api/stores/demo/merchant/team/staff') && method === 'POST') {
        return mockJson({
          id: 'sm-staff-2',
          merchantAccountId: 'acc-1',
          storeId: 'store-1',
          merchantAccountMembershipId: 'mam-new-1',
          role: 'StoreStaff',
          status: 'Active',
          createdAtUtc: '2026-12-30T10:00:00Z',
        });
      }
      if (url.endsWith('/api/stores/demo/merchant/team/staff/sm-staff-1/suspend') && method === 'POST') {
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.endsWith('/api/stores/demo/merchant/team/staff/sm-staff-1/remove') && method === 'POST') {
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      return mockJson(null, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <MerchantTeamSection slug="demo" />
      </AppPreferencesProvider>,
    );

    await waitFor(() => expect(screen.getByText('Tariq Manager')).toBeTruthy());
    expect(screen.getByText('Lina Staff')).toBeTruthy();

    // Manager sees Add Staff form and Remove button
    fireEvent.change(screen.getByLabelText('عضو متاح من الشركة'), {
      target: { value: 'mam-new-1' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'إضافة موظف' }));

    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(
          c =>
            String(c[0]).endsWith('/api/stores/demo/merchant/team/staff') &&
            (c[1] as RequestInit)?.method === 'POST',
        ),
      ).toBe(true),
    );

    // Manager suspends active staff
    fireEvent.click(screen.getByRole('button', { name: 'تعليق' }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(c =>
          String(c[0]).endsWith('/api/stores/demo/merchant/team/staff/sm-staff-1/suspend'),
        ),
      ).toBe(true),
    );

    // Manager removes staff via confirmation dialog
    fireEvent.click(screen.getByRole('button', { name: 'حذف' }));
    await waitFor(() => expect(screen.getByText('تأكيد حذف الموظف الإداري')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: 'تأكيد الحذف' }));

    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(c =>
          String(c[0]).endsWith('/api/stores/demo/merchant/team/staff/sm-staff-1/remove'),
        ),
      ).toBe(true),
    );
  });

  it('hides Add and Remove controls when viewer is StoreStaff (canManageStaff = false)', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      mockJson({
        manager: {
          storeMembershipId: 'sm-mgr',
          merchantAccountMembershipId: 'mam-mgr',
          userId: 'u-mgr',
          displayName: 'Tariq Manager',
          email: 'manager@demo.test',
          role: 'StoreManager',
          status: 'Active',
          createdAtUtc: '2026-12-01T10:00:00Z',
        },
        staff: [
          {
            storeMembershipId: 'sm-staff-1',
            merchantAccountMembershipId: 'mam-staff-1',
            userId: 'u-staff-1',
            displayName: 'Lina Staff',
            email: 'lina@demo.test',
            role: 'StoreStaff',
            status: 'Active',
            createdAtUtc: '2026-12-02T10:00:00Z',
          },
        ],
        canManageStaff: false,
        availableAccountMembers: [],
      }),
    );
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <MerchantTeamSection slug="demo" />
      </AppPreferencesProvider>,
    );

    await waitFor(() => expect(screen.getByText('Tariq Manager')).toBeTruthy());
    expect(screen.getByText('Lina Staff')).toBeTruthy();

    // Staff must NOT see Add Staff form, Suspend, or Remove button
    expect(screen.queryByRole('button', { name: 'إضافة موظف' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'تعليق' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'حذف' })).toBeNull();
    expect(screen.getByText(/إدارة الموظفين متاحة لمدير المتجر فقط/)).toBeTruthy();
  });
});
