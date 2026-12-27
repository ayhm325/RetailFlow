import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import type {
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints/merchant.api';
import { useAppPreferences } from '@/lib/app-preferences';
import { AppPreferencesProvider } from '@/lib/i18n';
import { MerchantOwnersSection } from './MerchantOwnersSection';

vi.mock('@/api/endpoints/merchant.api', () => ({
  merchantApi: {
    getOwners: vi.fn(),
    getOwnerInvitations: vi.fn(),
    inviteOwner: vi.fn(),
    resendOwnerInvitation: vi.fn(),
    revokeOwnerInvitation: vi.fn(),
    deactivateOwner: vi.fn(),
    reactivateOwner: vi.fn(),
  },
}));

const mockedApi = vi.mocked(merchantApi);

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

function makeOwner(id: string, name: string, email: string): PlatformMerchantAccountDto {
  return {
    userId: id,
    displayName: name,
    email,
    role: 'MerchantOwner',
    isActive: true,
    emailConfirmed: true,
    mfaEnrollmentStatus: 'Enrolled',
    createdAtUtc: '2026-12-01T10:00:00Z',
  };
}

function makeInvitation(id: string, email: string): PlatformMerchantInvitationDto {
  return {
    id,
    storeId: 'store-1',
    intendedEmail: email,
    status: 'Pending',
    role: 'MerchantOwner',
    invitedByUserId: 'owner-1',
    createdAtUtc: '2026-12-01T10:00:00Z',
    expiresAtUtc: '2026-12-08T10:00:00Z',
    acceptedAtUtc: null,
    revokedAtUtc: null,
  };
}

function renderSection(slug = 'demo-store', currentUserId?: string) {
  return render(
    <AppPreferencesProvider>
      <MerchantOwnersSection slug={slug} currentUserId={currentUserId} />
    </AppPreferencesProvider>,
  );
}

describe('MerchantOwnersSection', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('shows loading state initially and renders owners and invitations on success', async () => {
    const ownersDef = deferred<PlatformMerchantAccountDto[]>();
    const invDef = deferred<PlatformMerchantInvitationDto[]>();
    mockedApi.getOwners.mockReturnValueOnce(ownersDef.promise);
    mockedApi.getOwnerInvitations.mockReturnValueOnce(invDef.promise);

    renderSection('demo-store', 'owner-1');

    expect(screen.getByText(/Loading|جاري التحميل/)).toBeInTheDocument();
    expect(mockedApi.getOwners).toHaveBeenCalledTimes(1);
    expect(mockedApi.getOwnerInvitations).toHaveBeenCalledTimes(1);

    await act(async () => {
      ownersDef.resolve([makeOwner('owner-1', 'Alice Owner', 'alice@example.com')]);
      invDef.resolve([makeInvitation('inv-1', 'bob@example.com')]);
    });

    await waitFor(() => {
      expect(screen.getByText('Alice Owner')).toBeInTheDocument();
      expect(screen.getByText('bob@example.com')).toBeInTheDocument();
    });
  });

  it('renders a localized alert when initial data loading fails', async () => {
    localStorage.clear();
    mockedApi.getOwners.mockRejectedValueOnce(new Error('Failed to fetch'));
    mockedApi.getOwnerInvitations.mockResolvedValueOnce([]);

    renderSection();

    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent(
        /تعذر الاتصال بالخادم|Could not reach the server/,
      );
    });
  });

  it('localizes 409 last_active_owner_blocked and 403 errors in Arabic and English', async () => {
    localStorage.setItem('retailflow.lang', 'ar');
    mockedApi.getOwners.mockRejectedValueOnce(
      new ApiError(409, {
        title: 'Cannot deactivate last active MerchantOwner',
        detail: 'An Active store must retain at least one active MerchantOwner account.',
        code: 'last_active_owner_blocked',
      }),
    );
    mockedApi.getOwnerInvitations.mockResolvedValueOnce([]);

    const { unmount } = renderSection();
    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent('لا يمكن تعطيل آخر مالك نشط للمتجر.');
    });
    unmount();

    localStorage.setItem('retailflow.lang', 'en');
    mockedApi.getOwners.mockRejectedValueOnce(
      new ApiError(403, {
        title: 'Forbidden',
        detail: 'You are not allowed to manage owners.',
      }),
    );
    mockedApi.getOwnerInvitations.mockResolvedValueOnce([]);

    renderSection();
    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent(
        'You are not allowed to manage owners.',
      );
    });
    localStorage.clear();
  });

  it('aborts in-flight requests on unmount without updating unmounted state', async () => {
    const ownersDef = deferred<PlatformMerchantAccountDto[]>();
    const invDef = deferred<PlatformMerchantInvitationDto[]>();
    let capturedSignal: AbortSignal | undefined;
    mockedApi.getOwners.mockImplementationOnce((_slug, signal) => {
      capturedSignal = signal;
      return ownersDef.promise;
    });
    mockedApi.getOwnerInvitations.mockReturnValueOnce(invDef.promise);

    const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    const { unmount } = renderSection();

    expect(capturedSignal?.aborted).toBe(false);
    unmount();
    expect(capturedSignal?.aborted).toBe(true);

    await act(async () => {
      ownersDef.resolve([makeOwner('owner-1', 'Late Owner', 'late@example.com')]);
      invDef.resolve([]);
    });

    expect(errorSpy).not.toHaveBeenCalled();
    errorSpy.mockRestore();
  });

  it('ignores AbortError rejections without displaying an error banner', async () => {
    const abortErr = Object.assign(new Error('Aborted'), { name: 'AbortError' });
    mockedApi.getOwners.mockRejectedValueOnce(abortErr);
    mockedApi.getOwnerInvitations.mockResolvedValueOnce([]);

    renderSection();

    await act(async () => {
      await Promise.resolve();
    });

    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('protects against stale responses when a newer request supersedes an older one', async () => {
    const oldOwners = deferred<PlatformMerchantAccountDto[]>();
    const oldInvs = deferred<PlatformMerchantInvitationDto[]>();
    const newOwners = deferred<PlatformMerchantAccountDto[]>();
    const newInvs = deferred<PlatformMerchantInvitationDto[]>();
    let firstSignal: AbortSignal | undefined;

    mockedApi.getOwners
      .mockImplementationOnce((_slug, signal) => {
        firstSignal = signal;
        return oldOwners.promise;
      })
      .mockReturnValueOnce(newOwners.promise);
    mockedApi.getOwnerInvitations
      .mockReturnValueOnce(oldInvs.promise)
      .mockReturnValueOnce(newInvs.promise);

    const { rerender } = render(
      <AppPreferencesProvider>
        <MerchantOwnersSection slug="store-a" />
      </AppPreferencesProvider>,
    );

    rerender(
      <AppPreferencesProvider>
        <MerchantOwnersSection slug="store-b" />
      </AppPreferencesProvider>,
    );

    expect(firstSignal?.aborted).toBe(true);

    await act(async () => {
      newOwners.resolve([makeOwner('owner-b', 'Fresh Store B Owner', 'b@example.com')]);
      newInvs.resolve([]);
    });

    await waitFor(() => {
      expect(screen.getByText('Fresh Store B Owner')).toBeInTheDocument();
    });

    // Stale Store A response resolves AFTER Store B and must NOT overwrite it.
    await act(async () => {
      oldOwners.resolve([makeOwner('owner-a', 'Stale Store A Owner', 'a@example.com')]);
      oldInvs.resolve([]);
    });

    expect(screen.getByText('Fresh Store B Owner')).toBeInTheDocument();
    expect(screen.queryByText('Stale Store A Owner')).not.toBeInTheDocument();
  });

  it('refreshes owners and invitations after a successful invite mutation', async () => {
    mockedApi.getOwners
      .mockResolvedValueOnce([makeOwner('owner-1', 'Alice Owner', 'alice@example.com')])
      .mockResolvedValueOnce([makeOwner('owner-1', 'Alice Owner', 'alice@example.com')]);
    mockedApi.getOwnerInvitations
      .mockResolvedValueOnce([])
      .mockResolvedValueOnce([makeInvitation('inv-2', 'new-owner@example.com')]);
    mockedApi.inviteOwner.mockResolvedValueOnce(makeInvitation('inv-2', 'new-owner@example.com'));

    renderSection('demo-store', 'owner-1');

    await waitFor(() => {
      expect(screen.getByText('Alice Owner')).toBeInTheDocument();
    });

    const emailInput = screen.getByLabelText(/Invitee Email|البريد الإلكتروني للمدعو/);
    const totpInput = screen.getByLabelText(/Fresh TOTP Code|رمز TOTP الحديث/);
    fireEvent.change(emailInput, { target: { value: 'new-owner@example.com' } });
    fireEvent.change(totpInput, { target: { value: '123456' } });
    fireEvent.click(screen.getByRole('button', { name: /Invite Owner|دعوة مالك/ }));

    await waitFor(() => {
      expect(mockedApi.inviteOwner).toHaveBeenCalledWith(
        'demo-store',
        'new-owner@example.com',
        '123456',
      );
      expect(mockedApi.getOwners).toHaveBeenCalledTimes(2);
      expect(screen.getByText('new-owner@example.com')).toBeInTheDocument();
      expect(screen.getByRole('status')).toBeInTheDocument();
    });
    expect(totpInput).toHaveValue('');
  });

  it('does not refetch owners or invitations when toggling locale', async () => {
    function LocaleToggle() {
      const { toggleLang } = useAppPreferences();
      return (
        <button type="button" onClick={toggleLang}>
          ToggleLocale
        </button>
      );
    }

    mockedApi.getOwners.mockResolvedValue([makeOwner('owner-1', 'Alice Owner', 'alice@example.com')]);
    mockedApi.getOwnerInvitations.mockResolvedValue([]);

    render(
      <AppPreferencesProvider>
        <LocaleToggle />
        <MerchantOwnersSection slug="demo-store" />
      </AppPreferencesProvider>,
    );

    await waitFor(() => {
      expect(screen.getByText('Alice Owner')).toBeInTheDocument();
    });

    expect(mockedApi.getOwners).toHaveBeenCalledTimes(1);
    expect(mockedApi.getOwnerInvitations).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'ToggleLocale' }));
    fireEvent.click(screen.getByRole('button', { name: 'ToggleLocale' }));

    expect(mockedApi.getOwners).toHaveBeenCalledTimes(1);
    expect(mockedApi.getOwnerInvitations).toHaveBeenCalledTimes(1);
  });
});
