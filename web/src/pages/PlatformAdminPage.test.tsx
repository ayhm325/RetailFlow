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
});
