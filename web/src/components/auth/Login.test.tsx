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

    fireEvent.click(screen.getByRole('button', { name: 'لدي حساب بالفعل' }));
    expect(card.classList.contains('is-register')).toBe(false);

    fireEvent.click(document.getElementById('testToggleLang')!);
    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');
    expect(screen.getByRole('heading', { name: 'Sign In' })).toBeTruthy();
  });

  it('handles successful login with 2FA + recovery code, and disables submit while loading', async () => {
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
    fireEvent.change(document.getElementById('loginRecoveryCode')!, {
      target: { value: 'REC-01' },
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
      expect(onAuthenticated).toHaveBeenCalledWith(user);
      expect(onNavigate).toHaveBeenCalledWith('/s/demo');
    });

    const body = JSON.parse(fetchMock.mock.calls[0][1].body as string);
    expect(body).toEqual({
      email: 'ali@example.com',
      password: 'Str0ng!Pass',
      twoFactorCode: '123456',
      recoveryCode: 'REC-01',
    });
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
      expect(screen.getByText('Invalid email or password.')).toBeTruthy();
    });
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
        screen.getByText('If this address can be registered, further instructions will be sent.')
      ).toBeTruthy();
    });
    expect(onAuthenticated).not.toHaveBeenCalled();
    expect(onNavigate).not.toHaveBeenCalled();
  });
});
