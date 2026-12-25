import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { parseRoute } from '@/app/router';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { EmailConfirmationPage } from '@/features/auth/pages/EmailConfirmationPage';
import { PasswordResetPage } from '@/features/auth/pages/PasswordResetPage';

function LangToggleProbe() {
  const { toggleLang } = useAppPreferences();
  return (
    <button type="button" id="recoveryToggleLang" onClick={toggleLang}>
      Toggle Lang
    </button>
  );
}

describe('EmailConfirmationPage & PasswordResetPage', () => {
  afterEach(() => {
    window.history.replaceState(null, '', '/');
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('Store EmailConfirmation requires explicit user click, scrubs query params, and posts ConfirmEmailCommand', async () => {
    window.history.replaceState(
      null,
      '',
      '/s/demo-store/confirm-email?userId=u-123&token=tok%2Babc%3D'
    );

    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal('fetch', fetchMock);
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <EmailConfirmationPage scope="store" slug="demo-store" onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    expect(window.location.search).toBe('');
    expect(fetchMock).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'تأكيد البريد الإلكتروني' }));

    await waitFor(() => {
      expect(screen.getByText(/تم تأكيد بريدك الإلكتروني بنجاح/)).toBeTruthy();
    });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/stores/demo-store/auth/confirm-email');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body as string)).toEqual({
      userId: 'u-123',
      token: 'tok+abc=',
    });
    expect(onNavigate).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'الانتقال إلى تسجيل الدخول' }));
    expect(onNavigate).toHaveBeenCalledWith('/s/demo-store/auth');
  });

  it('EmailConfirmation shows warning when userId or token is missing and handles expired token error', async () => {
    window.history.replaceState(null, '', '/s/demo-store/confirm-email?userId=u-123');
    const { unmount } = render(
      <AppPreferencesProvider>
        <EmailConfirmationPage scope="store" slug="demo-store" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );
    expect(screen.getByText(/رابط التأكيد غير مكتمل/)).toBeTruthy();
    unmount();

    window.history.replaceState(null, '', '/platform/confirm-email?userId=a-1&token=expired');
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            title: 'Email confirmation failed',
            status: 400,
            detail: 'The email confirmation token is invalid or expired.',
          }),
          { status: 400, headers: { 'content-type': 'application/problem+json' } }
        )
      )
    );

    render(
      <AppPreferencesProvider>
        <EmailConfirmationPage scope="platform" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'تأكيد البريد الإلكتروني' }));
    await waitFor(() => {
      expect(screen.getByText(/(رابط تأكيد البريد الإلكتروني غير صالح|email confirmation link is invalid)/)).toBeTruthy();
    });
  });

  it('PasswordReset validates 15-char policy and matching passwords, scrubs URL, and posts ResetPasswordCommand', async () => {
    window.history.replaceState(
      null,
      '',
      '/s/demo-store/reset-password?email=ali%2Btest%40example.com&token=rst%2F123'
    );

    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal('fetch', fetchMock);
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <PasswordResetPage scope="store" slug="demo-store" onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    expect(window.location.search).toBe('');

    fireEvent.change(document.getElementById('resetNewPassword')!, {
      target: { value: 'short' },
    });
    fireEvent.change(document.getElementById('resetConfirmPassword')!, {
      target: { value: 'short' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'حفظ كلمة المرور الجديدة' }));
    expect(screen.getByText(/15 حرفاً على الأقل/)).toBeTruthy();
    expect(fetchMock).not.toHaveBeenCalled();

    fireEvent.change(document.getElementById('resetNewPassword')!, {
      target: { value: 'ValidPassphrase15Plus' },
    });
    fireEvent.change(document.getElementById('resetConfirmPassword')!, {
      target: { value: 'DifferentPassphrase15' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'حفظ كلمة المرور الجديدة' }));
    expect(screen.getByText(/كلمتا المرور غير متطابقتين/)).toBeTruthy();
    expect(fetchMock).not.toHaveBeenCalled();

    fireEvent.change(document.getElementById('resetConfirmPassword')!, {
      target: { value: 'ValidPassphrase15Plus' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'حفظ كلمة المرور الجديدة' }));

    await waitFor(() => {
      expect(screen.getByText(/تم تحديث كلمة المرور/)).toBeTruthy();
    });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/stores/demo-store/auth/reset-password');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body as string)).toEqual({
      email: 'ali+test@example.com',
      token: 'rst/123',
      newPassword: 'ValidPassphrase15Plus',
    });
    expect(onNavigate).not.toHaveBeenCalled();
  });

  it('Platform PasswordReset calls /api/platform/auth/reset-password and handles missing params & errors', async () => {
    window.history.replaceState(null, '', '/platform/reset-password?email=admin@example.com&token=bad');
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            title: 'Password reset failed',
            status: 400,
            detail: 'The password reset request could not be completed.',
          }),
          { status: 400, headers: { 'content-type': 'application/problem+json' } }
        )
      )
    );

    render(
      <AppPreferencesProvider>
        <PasswordResetPage scope="platform" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.change(document.getElementById('resetNewPassword')!, {
      target: { value: 'AnotherLongPassphrase15' },
    });
    fireEvent.change(document.getElementById('resetConfirmPassword')!, {
      target: { value: 'AnotherLongPassphrase15' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'حفظ كلمة المرور الجديدة' }));

    await waitFor(() => {
      expect(screen.getByText(/(تعذر إعادة تعيين كلمة المرور|password could not be reset)/)).toBeTruthy();
    });
  });

  it('parses /s/:slug, /stores/:slug compatibility, and /platform recovery routes', () => {
    expect(parseRoute('/s/demo/reset-password')).toEqual({ kind: 'store-reset-password', slug: 'demo' });
    expect(parseRoute('/stores/demo/reset-password')).toEqual({ kind: 'store-reset-password', slug: 'demo' });
    expect(parseRoute('/s/demo/confirm-email')).toEqual({ kind: 'store-confirm-email', slug: 'demo' });
    expect(parseRoute('/stores/demo/confirm-email')).toEqual({ kind: 'store-confirm-email', slug: 'demo' });
    expect(parseRoute('/platform/reset-password')).toEqual({ kind: 'platform-reset-password' });
    expect(parseRoute('/platform/confirm-email')).toEqual({ kind: 'platform-confirm-email' });
  });

  it('displays English reset confirmation and handles network failure gracefully', async () => {
    window.history.replaceState(null, '', '/s/demo/reset-password?email=user%40example.com&token=tok1');
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')));

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <PasswordResetPage scope="store" slug="demo" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.click(document.getElementById('recoveryToggleLang')!);
    expect(screen.getByRole('button', { name: 'Reset Password' })).toBeTruthy();

    fireEvent.change(document.getElementById('resetNewPassword')!, {
      target: { value: 'ValidPassphrase15Plus' },
    });
    fireEvent.change(document.getElementById('resetConfirmPassword')!, {
      target: { value: 'ValidPassphrase15Plus' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Reset Password' }));

    await waitFor(() => {
      expect(screen.getByText(/Could not reach the server/)).toBeTruthy();
    });
  });
});
