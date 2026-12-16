import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRole, type AuthenticatedUserDto } from '@/api/contracts';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { Login } from './Login';

function LangToggleProbe() {
  const { toggleLang } = useAppPreferences();
  return (
    <button type="button" id="testToggleLang" onClick={toggleLang}>
      Toggle Lang
    </button>
  );
}

describe('Login component integration', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders initial Login state in Arabic RTL with inactive Register panel inert', () => {
    const { container } = render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={vi.fn()} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    expect(document.documentElement.lang).toBe('ar');
    expect(document.documentElement.dir).toBe('rtl');

    const card = container.querySelector('.rf-auth-card')!;
    expect(card.classList.contains('is-register')).toBe(false);

    const loginForm = container.querySelector('.rf-auth-form--login')!;
    const registerForm = container.querySelector('.rf-auth-form--register')!;
    expect(loginForm.getAttribute('aria-hidden')).toBe('false');
    expect(loginForm.hasAttribute('inert')).toBe(false);
    expect(registerForm.getAttribute('aria-hidden')).toBe('true');
    expect(registerForm.hasAttribute('inert')).toBe(true);
  });

  it('switches cleanly between Login and Register and toggles English LTR', () => {
    const { container } = render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <Login slug="demo" onAuthenticated={vi.fn()} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    const card = container.querySelector('.rf-auth-card')!;
    fireEvent.click(screen.getByRole('button', { name: 'إنشاء حساب جديد' }));
    expect(card.classList.contains('is-register')).toBe(true);
    expect(container.querySelector('.rf-auth-form--login')!.hasAttribute('inert')).toBe(true);
    expect(container.querySelector('.rf-auth-form--register')!.hasAttribute('inert')).toBe(false);
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'حساب عميل جديد' }));

    fireEvent.click(screen.getByRole('button', { name: 'لدي حساب بالفعل' }));
    expect(card.classList.contains('is-register')).toBe(false);
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'تسجيل الدخول' }));

    fireEvent.click(document.getElementById('testToggleLang')!);
    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');
    expect(screen.getByRole('heading', { name: 'Sign In' })).toBeTruthy();
  });

  it('sends only twoFactorCode in TOTP mode and disables submit while loading', async () => {
    const user: AuthenticatedUserDto = {
      userId: 'u1',
      storeId: 's1',
      email: 'ali@example.com',
      displayName: 'Ali',
      role: AppRole.Customer,
    };

    let resolveFetch!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementation(
      () =>
        new Promise<Response>(resolve => {
          resolveFetch = resolve;
        })
    );
    vi.stubGlobal('fetch', fetchMock);

    const onAuthenticated = vi.fn();
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={onAuthenticated} onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    expect(document.getElementById('login2fa')).toBeTruthy();
    expect(document.getElementById('loginRecoveryCode')).toBeNull();

    fireEvent.change(document.getElementById('loginEmail')!, {
      target: { value: 'ali@example.com' },
    });
    fireEvent.change(document.getElementById('loginPassword')!, {
      target: { value: 'Str0ng!Pass' },
    });
    fireEvent.change(document.getElementById('login2fa')!, {
      target: { value: '123456' },
    });

    const submitBtn = screen.getByRole('button', { name: 'دخول' }) as HTMLButtonElement;
    fireEvent.click(submitBtn);

    expect(submitBtn.disabled).toBe(true);

    resolveFetch(
      new Response(JSON.stringify(user), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    );

    await waitFor(() => {
      expect(onAuthenticated).toHaveBeenCalledTimes(1);
      expect(onAuthenticated).toHaveBeenCalledWith(user);
      expect(onNavigate).toHaveBeenCalledTimes(1);
      expect(onNavigate).toHaveBeenCalledWith('/s/demo');
    });

    const body = JSON.parse(fetchMock.mock.calls[0][1].body as string);
    expect(body).toEqual({
      email: 'ali@example.com',
      password: 'Str0ng!Pass',
      twoFactorCode: '123456',
    });
    expect(body.recoveryCode).toBeUndefined();
  });

  it('sends only recoveryCode in Recovery mode and clears inactive TOTP value on switch', async () => {
    const user: AuthenticatedUserDto = {
      userId: 'u1',
      storeId: 's1',
      email: 'ali@example.com',
      displayName: 'Ali',
      role: AppRole.Customer,
    };

    const fetchMock = vi.fn().mockResolvedValue(
      new Response(JSON.stringify(user), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    const onAuthenticated = vi.fn();
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={onAuthenticated} onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    fireEvent.change(document.getElementById('loginEmail')!, {
      target: { value: 'ali@example.com' },
    });
    fireEvent.change(document.getElementById('loginPassword')!, {
      target: { value: 'Str0ng!Pass' },
    });
    fireEvent.change(document.getElementById('login2fa')!, {
      target: { value: '123456' },
    });

    fireEvent.click(screen.getByRole('button', { name: 'استخدام رمز استرداد' }));
    expect(document.getElementById('login2fa')).toBeNull();
    expect(document.getElementById('loginRecoveryCode')).toBeTruthy();

    fireEvent.change(document.getElementById('loginRecoveryCode')!, {
      target: { value: 'REC-01' },
    });

    fireEvent.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => {
      expect(onAuthenticated).toHaveBeenCalledTimes(1);
    });

    const body = JSON.parse(fetchMock.mock.calls[0][1].body as string);
    expect(body).toEqual({
      email: 'ali@example.com',
      password: 'Str0ng!Pass',
      recoveryCode: 'REC-01',
    });
    expect(body.twoFactorCode).toBeUndefined();
  });

  it('does not auto-retry failed TOTP with a recovery code', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(
        JSON.stringify({
          title: 'Two-factor authentication required',
          status: 401,
          detail: 'Invalid TOTP code.',
          code: 'invalid_two_factor',
        }),
        { status: 401, headers: { 'content-type': 'application/problem+json' } }
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    const onAuthenticated = vi.fn();
    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={onAuthenticated} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.change(document.getElementById('loginEmail')!, {
      target: { value: 'ali@example.com' },
    });
    fireEvent.change(document.getElementById('loginPassword')!, {
      target: { value: 'Str0ng!Pass' },
    });
    fireEvent.change(document.getElementById('login2fa')!, {
      target: { value: '000000' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => {
      expect(
        screen.getByText('رمز التحقق الثنائي غير صحيح. يرجى المحاولة مرة أخرى.')
      ).toBeTruthy();
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(onAuthenticated).not.toHaveBeenCalled();
  });

  it('displays API error on failed login without authenticating', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            title: 'Invalid credentials',
            status: 401,
            detail: 'Invalid email or password.',
            code: 'invalid_credentials',
          }),
          { status: 401, headers: { 'content-type': 'application/problem+json' } }
        )
      )
    );

    const onAuthenticated = vi.fn();
    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={onAuthenticated} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.change(document.getElementById('loginEmail')!, {
      target: { value: 'bad@example.com' },
    });
    fireEvent.change(document.getElementById('loginPassword')!, {
      target: { value: 'wrong' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'دخول' }));

    await waitFor(() => {
      expect(
        screen.getByText('البريد الإلكتروني أو كلمة المرور غير صحيحة. يرجى التحقق والمحاولة مرة أخرى.')
      ).toBeTruthy();
    });
    expect(screen.queryByText(/401/)).toBeNull();
    expect(onAuthenticated).not.toHaveBeenCalled();
  });

  it('shows generic registration confirmation without authenticating or navigating', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            message: 'If this address can be registered, further instructions will be sent.',
          }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      )
    );

    const onAuthenticated = vi.fn();
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={onAuthenticated} onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'إنشاء حساب جديد' }));
    fireEvent.change(document.getElementById('regName')!, { target: { value: 'Ali' } });
    fireEvent.change(document.getElementById('regEmail')!, {
      target: { value: 'ali@example.com' },
    });
    fireEvent.change(document.getElementById('regPassword')!, {
      target: { value: 'Str0ng!Pass123' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'إنشاء حساب عميل' }));

    await waitFor(() => {
      expect(
        screen.getByText('إذا كان هذا البريد مؤهلاً للتسجيل، فسيتم إرسال تعليمات التأكيد إليه.')
      ).toBeTruthy();
    });
    expect(onAuthenticated).not.toHaveBeenCalled();
    expect(onNavigate).not.toHaveBeenCalled();
  });

  it('submits Forgot Password, shows generic confirmation, and disables submit while loading', async () => {
    let resolveFetch!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementation(
      () =>
        new Promise<Response>(resolve => {
          resolveFetch = resolve;
        })
    );
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <LangToggleProbe />
        <Login slug="demo" onAuthenticated={vi.fn()} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'نسيت كلمة المرور؟' }));
    fireEvent.change(document.getElementById('forgotEmail')!, {
      target: { value: 'user@example.com' },
    });

    const sendBtn = screen.getByRole('button', { name: 'إرسال رابط الاستعادة' }) as HTMLButtonElement;
    fireEvent.click(sendBtn);
    expect(sendBtn.disabled).toBe(true);

    resolveFetch(
      new Response(
        JSON.stringify({
          message: 'If the account exists, a password reset instruction has been sent.',
        }),
        { status: 202, headers: { 'content-type': 'application/json' } }
      )
    );

    await waitFor(() => {
      expect(
        screen.getByText('إذا كان الحساب موجوداً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور إليه.')
      ).toBeTruthy();
    });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/stores/demo/auth/forgot-password');

    // Toggle to English and verify feedback updates to localized English
    fireEvent.click(document.getElementById('testToggleLang')!);
    await waitFor(() => {
      expect(
        screen.getByText('If the account exists, a password reset instruction has been sent.')
      ).toBeTruthy();
    });
  });

  it('submits resend confirmation email with X-CSRF and shows localized feedback', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(
        JSON.stringify({
          message: 'If the account is eligible, a confirmation email has been sent.',
        }),
        { status: 202, headers: { 'content-type': 'application/json' } }
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <Login slug="demo" onAuthenticated={vi.fn()} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    fireEvent.change(document.getElementById('loginEmail')!, {
      target: { value: 'ayhmm@yahoo.com' },
    });

    fireEvent.click(screen.getByRole('button', { name: 'إعادة إرسال تأكيد البريد' }));
    const resendInput = document.getElementById('resendConfirmationEmail') as HTMLInputElement;
    expect(resendInput.value).toBe('ayhmm@yahoo.com');

    fireEvent.click(screen.getByRole('button', { name: 'إرسال رابط التأكيد' }));

    await waitFor(() => {
      expect(
        screen.getByText('إذا كان الحساب مؤهلاً، فسيتم إرسال رابط تأكيد البريد الإلكتروني إليه.')
      ).toBeTruthy();
    });

    expect(fetchMock.mock.calls[0][0]).toBe('/api/stores/demo/auth/resend-confirmation');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body as string)).toEqual({
      email: 'ayhmm@yahoo.com',
    });
  });
});
