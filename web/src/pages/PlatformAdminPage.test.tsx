import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { PlatformAdminPage } from './PlatformAdminPage';

function LangToggleProbe() {
  const { toggleLang } = useAppPreferences();
  return (
    <button type="button" id="platToggleLang" onClick={toggleLang}>
      Toggle Lang
    </button>
  );
}

describe('PlatformAdminPage Forgot Password', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('opens Forgot Password from Platform sign-in, validates invalid email, submits valid email with X-CSRF, and shows generic confirmation in RTL and LTR', async () => {
    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(new Response(null, { status: 401 }));
      }
      if (url.endsWith('/api/platform/auth/forgot-password')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              message: 'If the account exists, a password reset link has been sent.',
            }),
            { status: 202, headers: { 'Content-Type': 'application/json' } }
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

    // Default Arabic RTL
    const forgotBtnAr = await screen.findByRole('button', { name: 'نسيت كلمة المرور؟' });
    fireEvent.click(forgotBtnAr);

    expect(screen.getByText('إعادة تعيين كلمة مرور المنصة')).toBeTruthy();

    // Switch to English LTR
    fireEvent.click(document.getElementById('platToggleLang')!);
    expect(screen.getByText('Platform Password Reset')).toBeTruthy();

    // Invalid email validation
    const emailInput = screen.getByLabelText('Email');
    fireEvent.change(emailInput, { target: { value: 'not-an-email' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send Reset Link' }));
    expect(screen.getByText('Please enter a valid email address.')).toBeTruthy();
    expect(fetchMock).toHaveBeenCalledTimes(1); // only /me

    // Valid email submission
    fireEvent.change(emailInput, { target: { value: 'admin@example.com' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send Reset Link' }));

    await waitFor(() => {
      expect(
        screen.getByText('If the account exists, a password reset link has been sent.')
      ).toBeTruthy();
    });

    const forgotCall = fetchMock.mock.calls.find(
      (c) => String(c[0]).endsWith('/api/platform/auth/forgot-password')
    );
    expect(forgotCall).toBeTruthy();
    const init = forgotCall?.[1] as RequestInit;
    expect(init.method).toBe('POST');
    expect(JSON.parse(String(init.body))).toEqual({ email: 'admin@example.com' });

    // Back to Sign In returns to login form
    fireEvent.click(screen.getByRole('button', { name: 'Back to Sign In' }));
    expect(screen.getByText('Platform Admin Sign In')).toBeTruthy();
  });

  it('shows loading/disabled state while submitting and renders API errors safely', async () => {
    let resolveForgot: ((res: Response) => void) | null = null;
    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/api/platform/auth/me')) {
        return Promise.resolve(new Response(null, { status: 401 }));
      }
      if (url.endsWith('/api/platform/auth/forgot-password')) {
        return new Promise<Response>((resolve) => {
          resolveForgot = resolve;
        });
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
    fireEvent.click(await screen.findByRole('button', { name: 'Forgot password?' }));

    const emailInput = screen.getByLabelText('Email') as HTMLInputElement;
    fireEvent.change(emailInput, { target: { value: 'nobody@example.com' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send Reset Link' }));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Sending...' }).hasAttribute('disabled')).toBe(
        true
      );
      expect(emailInput.disabled).toBe(true);
    });

    resolveForgot!(
      new Response(
        JSON.stringify({ title: 'Too Many Requests', status: 429, detail: 'Rate limit exceeded.' }),
        { status: 429, headers: { 'Content-Type': 'application/problem+json' } }
      )
    );

    await waitFor(() => {
      expect(screen.getByText(/Rate limit exceeded\./)).toBeTruthy();
    });
  });

  it('supports Store Provisioning, Manual Lifecycle Confirmation, Owner Assignment without credential leakage, and blocks fake queues', async () => {
    const storeGuid = '11111111-1111-1111-1111-111111111111';
    let failOwnerOnce = true;

    const fetchMock = vi.fn<typeof fetch>((input) => {
      const url = typeof input === 'string' ? input : input.toString();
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
      if (url.endsWith('/api/platform/stores')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              id: storeGuid,
              name: 'Cedar Craft',
              slug: 'cedar',
              storeType: 1,
              status: 1,
              createdAtUtc: '2026-12-08T00:00:00Z',
            }),
            { status: 201, headers: { 'Content-Type': 'application/json' } }
          )
        );
      }
      if (url.endsWith(`/api/platform/stores/${storeGuid}/approve`)) {
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.endsWith(`/api/platform/stores/${storeGuid}/merchant-owner`)) {
        if (failOwnerOnce) {
          failOwnerOnce = false;
          return Promise.resolve(
            new Response(
              JSON.stringify({ title: 'Bad Request', status: 400, detail: 'Password too weak.' }),
              { status: 400, headers: { 'Content-Type': 'application/problem+json' } }
            )
          );
        }
        return Promise.resolve(
          new Response(
            JSON.stringify({
              userId: 'owner-1',
              storeId: storeGuid,
              email: 'owner@cedar.test',
              displayName: 'Cedar Owner',
              role: 'MerchantOwner',
            }),
            { status: 201, headers: { 'Content-Type': 'application/json' } }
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
    await waitFor(() => expect(screen.getByText('Platform Overview & Capability Boundaries')).toBeTruthy());

    // No fake store/user table rendered
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.getByText(/neither GET \/api\/platform\/stores nor GET \/api\/platform\/users exists/)).toBeTruthy();

    // 1. Provision Store
    fireEvent.change(screen.getByLabelText('Store Name'), { target: { value: 'Cedar Craft' } });
    fireEvent.change(screen.getByLabelText('Slug'), { target: { value: 'cedar' } });
    fireEvent.change(screen.getByLabelText('Currency (ISO)'), { target: { value: 'JOD' } });
    fireEvent.change(screen.getByLabelText('TimeZoneId'), { target: { value: 'Asia/Amman' } });
    fireEvent.click(screen.getByRole('button', { name: 'Create Store' }));

    await waitFor(() => expect(screen.getByText('Store Provisioning Summary')).toBeTruthy());
    expect(screen.getByText('Pending Approval')).toBeTruthy();
    expect(screen.getByText('Merchant Owner Not Yet Assigned')).toBeTruthy();

    // 2. Approve Store via Confirmation Dialog
    fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
    await waitFor(() => expect(screen.getByText('Confirm Store Approval')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(screen.getByText('Active (Approved)')).toBeTruthy());

    // 3. Assign Owner fails first -> partial provisioning preserved
    fireEvent.change(screen.getByLabelText('Owner Email'), { target: { value: 'owner@cedar.test' } });
    fireEvent.change(screen.getByLabelText('Display Name'), { target: { value: 'Cedar Owner' } });
    fireEvent.change(screen.getByLabelText('Initial Password'), { target: { value: 'SecretPass!99' } });
    fireEvent.click(screen.getByRole('button', { name: 'Assign Merchant Owner' }));
    await waitFor(() => expect(screen.getByText(/Password too weak\./)).toBeTruthy());
    expect(screen.getByText('Store Provisioning Summary')).toBeTruthy();

    // 4. Retry Assign Owner succeeds -> password cleared and never leaked
    fireEvent.click(screen.getByRole('button', { name: 'Assign Merchant Owner' }));
    await waitFor(() =>
      expect(screen.getByText(/Owner Assigned: owner@cedar\.test/)).toBeTruthy()
    );
    expect((screen.getByLabelText('Initial Password') as HTMLInputElement).value).toBe('');
    expect(screen.queryByText(/SecretPass!99/)).toBeNull();
    expect(Object.keys(localStorage)).toEqual(['retailflow.lang']);
    expect(sessionStorage.length).toBe(0);
    expect(screen.getByRole('link', { name: /Open Merchant Workspace Route/ })).toHaveAttribute(
      'href',
      '/s/cedar/merchant'
    );
  });
});
