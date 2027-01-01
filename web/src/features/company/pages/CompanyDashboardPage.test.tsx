import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { companyApi } from '../api/company-api';
import { CompanyDashboardPage } from './CompanyDashboardPage';

vi.mock('../api/company-api', () => ({
  companyApi: {
    getOverview: vi.fn(),
    listInvitations: vi.fn(),
    renameCompany: vi.fn(),
    createPendingStore: vi.fn(),
    appointOrReplaceStoreManager: vi.fn(),
    inviteStoreManager: vi.fn(),
    resendStoreManagerInvitation: vi.fn(),
    revokeStoreManagerInvitation: vi.fn(),
    createAccountInvitation: vi.fn(),
    resendAccountInvitation: vi.fn(),
    revokeAccountInvitation: vi.fn(),
    revokeMembership: vi.fn(),
    reactivateMembership: vi.fn(),
  },
}));

describe('CompanyDashboardPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(companyApi.listInvitations).mockResolvedValue([]);
    vi.mocked(companyApi.getOverview).mockResolvedValue({
      account: {
        id: 'acct-12345678',
        name: 'Company-DEFAULT',
        status: 1,
        foundingOwnerMembershipId: 'mem-1',
      },
      stores: [
        {
          id: 'store-existing-1',
          merchantAccountId: 'acct-12345678',
          name: 'Flagship Store',
          slug: 'flagship',
          storeType: 'OnlineOnly',
          status: 2,
          createdAtUtc: '2026-12-20T10:00:00Z',
          activeManager: {
            storeMembershipId: 'sm-1',
            merchantAccountMembershipId: 'mem-mgr-1',
            userId: 'u-mgr-1',
            displayName: 'Tariq Manager',
            email: 'tariq@company.test',
          },
        },
      ],
      members: [
        {
          merchantAccountMembershipId: 'mem-mgr-1',
          userId: 'u-mgr-1',
          displayName: 'Tariq Manager',
          email: 'tariq@company.test',
          role: 'Owner',
          status: 'Active',
        },
      ],
    });
  });

  it('loads persisted overview, renders store details and navigates to store dashboard', async () => {
    const onNavigate = vi.fn();
    render(
      <AppPreferencesProvider>
        <CompanyDashboardPage
          merchantAccountId="acct-12345678"
          section="stores"
          onNavigate={onNavigate}
        />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Flagship Store')).toBeInTheDocument();
    });
    expect(screen.getByText('Tariq Manager')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Open Store|إدارة المتجر/ }));
    expect(onNavigate).toHaveBeenCalledWith('/s/flagship/merchant/overview');
  });

  it('renders Company settings and renames the company', async () => {
    vi.mocked(companyApi.renameCompany).mockResolvedValueOnce({
      id: 'acct-12345678',
      name: 'ABC Trading Co.',
      status: 1,
      foundingOwnerMembershipId: 'mem-1',
    });

    render(
      <AppPreferencesProvider>
        <CompanyDashboardPage
          merchantAccountId="acct-12345678"
          section="settings"
          initialCompanyName="Company-DEFAULT"
        />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByDisplayValue('Company-DEFAULT')).toBeInTheDocument();
    });

    const input = screen.getByLabelText(/Company Name|اسم الشركة/);
    fireEvent.change(input, { target: { value: 'ABC Trading Co.' } });
    fireEvent.click(screen.getByRole('button', { name: /Save Company Name|حفظ اسم الشركة/ }));

    await waitFor(() => {
      expect(companyApi.renameCompany).toHaveBeenCalledWith('acct-12345678', 'ABC Trading Co.');
    });
  });

  it('opens New Store sheet and creates a new store starting in Pending Approval', async () => {
    vi.mocked(companyApi.createPendingStore).mockResolvedValueOnce({
      id: 'store-1',
      merchantAccountId: 'acct-12345678',
      name: 'ABC Electronics',
      slug: 'abc-electronics',
      storeType: 'OnlineOnly',
      status: 1,
      createdAtUtc: '2026-12-30T11:00:00Z',
    });

    render(
      <AppPreferencesProvider>
        <CompanyDashboardPage merchantAccountId="acct-12345678" section="stores" />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(companyApi.getOverview).toHaveBeenCalledWith('acct-12345678', expect.anything());
    });

    fireEvent.click(screen.getByRole('button', { name: /New Store|متجر جديد/ }));
    fireEvent.change(screen.getByLabelText(/Store Name|اسم المتجر/), {
      target: { value: 'ABC Electronics' },
    });
    fireEvent.change(screen.getByLabelText(/Slug|الرابط المختصر/), {
      target: { value: 'abc-electronics' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Create Store|إنشاء المتجر/ }));

    await waitFor(() => {
      expect(companyApi.createPendingStore).toHaveBeenCalledWith(
        'acct-12345678',
        expect.objectContaining({ name: 'ABC Electronics', slug: 'abc-electronics' })
      );
    });
  });

  it('renders Company Team and sends a StoreManager invitation', async () => {
    vi.mocked(companyApi.inviteStoreManager).mockResolvedValueOnce({
      id: 'inv-1',
      scope: 'Store',
      targetMerchantAccountId: 'acct-12345678',
      storeId: 'store-existing-1',
      merchantAccountRole: 'Member',
      storeMembershipRole: 'StoreManager',
      intendedEmail: 'newmgr@company.test',
      invitedByUserId: 'u-1',
      status: 'Pending',
      createdAtUtc: '2026-12-31T10:00:00Z',
      expiresAtUtc: '2027-01-07T10:00:00Z',
      acceptedAtUtc: null,
      acceptedUserId: null,
      revokedAtUtc: null,
    });

    render(
      <AppPreferencesProvider>
        <CompanyDashboardPage merchantAccountId="acct-12345678" section="managers" />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByLabelText(/Manager Email|البريد الإلكتروني/)).toBeInTheDocument();
    });

    fireEvent.change(screen.getByLabelText(/Manager Email|البريد الإلكتروني/), {
      target: { value: 'newmgr@company.test' },
    });
    fireEvent.click(screen.getByRole('button', { name: /^Invite$|^دعوة$/ }));

    await waitFor(() => {
      expect(companyApi.inviteStoreManager).toHaveBeenCalledWith(
        'acct-12345678',
        'store-existing-1',
        'newmgr@company.test'
      );
    });
  });
});
