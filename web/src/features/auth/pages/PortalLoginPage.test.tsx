import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { PortalLoginPage } from './PortalLoginPage';

function renderPortal(onNavigate = vi.fn()) {
  render(
    <AppPreferencesProvider>
      <PortalLoginPage onNavigate={onNavigate} />
    </AppPreferencesProvider>
  );
  return { onNavigate };
}

describe('PortalLoginPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('signs in Platform Admin without slug and navigates to /platform', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      Promise.resolve(new Response(JSON.stringify({ userId: 'u-1' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    );
    vi.stubGlobal('fetch', fetchMock);
    const { onNavigate } = renderPortal();

    fireEvent.click(screen.getByRole('radio', { name: 'أدمن المنصة' }));
    expect(screen.queryByLabelText(/Slug/)).toBeNull();

    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'admin@retailflow.test' } });
    fireEvent.change(screen.getByLabelText('كلمة المرور'), { target: { value: 'Passw0rd!' } });
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }));

    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/platform'));
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/platform/auth/login'),
      expect.objectContaining({ method: 'POST' })
    );
  });

  it('signs in Company Owner with companySlug and navigates to /company/{merchantAccountId}', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      Promise.resolve(
        new Response(JSON.stringify({ merchantAccountId: 'acc-123' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        })
      )
    );
    vi.stubGlobal('fetch', fetchMock);
    const { onNavigate } = renderPortal();

    fireEvent.click(screen.getByRole('radio', { name: 'صاحب شركة' }));
    fireEvent.change(screen.getByLabelText(/Company Slug/), { target: { value: 'ABC-Company' } });
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'owner@abc.test' } });
    fireEvent.change(screen.getByLabelText('كلمة المرور'), { target: { value: 'Passw0rd!' } });
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }));

    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/company/acc-123'));
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/companies/abc-company/auth/login'),
      expect.objectContaining({ method: 'POST' })
    );
  });

  it('redirects Store Team to /s/{slug}/auth when server returns mfaChallengeRequired', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      Promise.resolve(
        new Response(JSON.stringify({ mfaChallengeRequired: true, mfaChallengeType: 'enrollment' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        })
      )
    );
    vi.stubGlobal('fetch', fetchMock);
    const { onNavigate } = renderPortal();

    fireEvent.change(screen.getByLabelText(/Store Slug/), { target: { value: 'my-store' } });
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'manager@store.test' } });
    fireEvent.change(screen.getByLabelText('كلمة المرور'), { target: { value: 'Passw0rd!' } });
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }));

    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/my-store/auth'));
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/stores/my-store/merchant/auth/login'),
      expect.objectContaining({ method: 'POST' })
    );
  });

  it('submits forgot-password for Platform Admin and Store Team, and blocks unsupported Company Owner reset', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      Promise.resolve(
        new Response(JSON.stringify({ message: 'sent' }), {
          status: 202,
          headers: { 'Content-Type': 'application/json' },
        })
      )
    );
    vi.stubGlobal('fetch', fetchMock);
    renderPortal();

    // Platform Admin forgot password
    fireEvent.click(screen.getByRole('radio', { name: 'أدمن المنصة' }));
    fireEvent.click(screen.getByRole('button', { name: 'نسيت كلمة المرور؟' }));
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'admin@retailflow.test' } });
    fireEvent.click(screen.getByRole('button', { name: 'إرسال رابط إعادة التعيين' }));

    await waitFor(() =>
      expect(screen.getByText('إذا كان هذا البريد مؤهلاً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور.')).toBeTruthy()
    );
    expect(fetchMock).toHaveBeenLastCalledWith(
      expect.stringContaining('/api/platform/auth/forgot-password'),
      expect.objectContaining({ method: 'POST' })
    );

    // Store Team forgot password
    fireEvent.click(screen.getByRole('radio', { name: 'مدير / موظف متجر' }));
    fireEvent.change(screen.getByLabelText(/Store Slug/), { target: { value: 'dar-al-hiraf' } });
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'staff@dar.test' } });
    fireEvent.click(screen.getByRole('button', { name: 'إرسال رابط إعادة التعيين' }));

    await waitFor(() =>
      expect(fetchMock).toHaveBeenLastCalledWith(
        expect.stringContaining('/api/stores/dar-al-hiraf/auth/forgot-password'),
        expect.objectContaining({ method: 'POST' })
      )
    );

    // Company Owner forgot password is disabled without calling wrong endpoint
    const callCountBefore = fetchMock.mock.calls.length;
    fireEvent.click(screen.getByRole('radio', { name: 'صاحب شركة' }));
    expect(screen.getByText(/غير مفعّلة على الخادم بعد/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إرسال رابط إعادة التعيين' }).hasAttribute('disabled')).toBe(true);
    expect(fetchMock.mock.calls.length).toBe(callCountBefore);
  });

  it('clears the 6-digit TOTP field when sign-in fails', async () => {
    const fetchMock = vi.fn<typeof fetch>(() =>
      Promise.resolve(
        new Response(
          JSON.stringify({ title: 'Invalid code', status: 401, detail: 'Invalid authenticator code.' }),
          { status: 401, headers: { 'Content-Type': 'application/problem+json' } }
        )
      )
    );
    vi.stubGlobal('fetch', fetchMock);
    renderPortal();

    fireEvent.click(screen.getByRole('radio', { name: 'أدمن المنصة' }));
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'admin@retailflow.test' } });
    fireEvent.change(screen.getByLabelText('كلمة المرور'), { target: { value: 'Passw0rd!' } });

    const totpInput = document.getElementById('portal-totp-0') as HTMLInputElement;
    fireEvent.paste(totpInput, {
      clipboardData: { getData: () => '123456' },
    });
    expect(screen.getByText('6')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }));

    await waitFor(() => {
      expect(screen.getByRole('alert')).toBeTruthy();
      expect(screen.getByText('6').style.opacity).toBe('0');
    });
    expect(JSON.parse(String(fetchMock.mock.calls[0]?.[1]?.body))).toEqual(
      expect.objectContaining({ twoFactorCode: '123456' })
    );

    // Submitting again without re-entering code sends twoFactorCode: null
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }));
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
    expect(JSON.parse(String(fetchMock.mock.calls[1]?.[1]?.body))).toEqual(
      expect.objectContaining({ twoFactorCode: null })
    );
  });
});
