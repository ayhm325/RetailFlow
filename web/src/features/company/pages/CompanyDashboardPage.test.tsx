import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi, beforeEach } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { companyApi } from '../api/company-api';
import { CompanyDashboardPage } from './CompanyDashboardPage';

vi.mock('@/components/effects/LiquidEther', () => ({
  default: () => <div data-testid="liquid-ether-mock" />,
}));

vi.mock('../api/company-api', () => ({
  companyApi: {
    getOverview: vi.fn(),
    renameCompany: vi.fn(),
    createPendingStore: vi.fn(),
    appointOrReplaceStoreManager: vi.fn(),
  },
}));

describe('CompanyDashboardPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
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

  it('renders Company hero and renames the company', async () => {
    vi.mocked(companyApi.renameCompany).mockResolvedValueOnce({
      id: 'acct-12345678',
      name: 'ABC Trading Co.',
      status: 1,
      foundingOwnerMembershipId: 'mem-1',
    });

    render(
      <AppPreferencesProvider>
        <CompanyDashboardPage merchantAccountId="acct-12345678" initialCompanyName="Company-DEFAULT" />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Company-DEFAULT' })).toBeInTheDocument();
    });

    const input = screen.getByLabelText(/Company Name|اسم الشركة/);
    fireEvent.change(input, { target: { value: 'ABC Trading Co.' } });
    fireEvent.click(screen.getByRole('button', { name: /Save Company Name|حفظ اسم الشركة/ }));

    await waitFor(() => {
      expect(companyApi.renameCompany).toHaveBeenCalledWith('acct-12345678', 'ABC Trading Co.');
    });
    expect(screen.getByRole('heading', { name: 'ABC Trading Co.' })).toBeInTheDocument();
  });

  it('creates a new store starting in Pending Approval', async () => {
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
        <CompanyDashboardPage merchantAccountId="acct-12345678" />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(companyApi.getOverview).toHaveBeenCalledWith('acct-12345678', expect.anything());
    });

    fireEvent.change(screen.getByLabelText(/Store Name|اسم المتجر/), { target: { value: 'ABC Electronics' } });
    fireEvent.change(screen.getByLabelText(/Slug|الرابط المختصر/), { target: { value: 'abc-electronics' } });
    fireEvent.click(screen.getByRole('button', { name: /Create Store|إنشاء المتجر/ }));

    await waitFor(() => {
      expect(companyApi.createPendingStore).toHaveBeenCalledWith(
        'acct-12345678',
        expect.objectContaining({ name: 'ABC Electronics', slug: 'abc-electronics' })
      );
    });
  });
});
