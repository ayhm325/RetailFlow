import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { PasswordResetPage } from '@/features/auth/pages/PasswordResetPage';

describe('PasswordResetPage password field integration', () => {
  afterEach(() => {
    window.history.replaceState({}, '', '/');
    vi.restoreAllMocks();
  });

  it('keeps PasswordResetPage new password and confirmation toggles independent', () => {
    window.history.replaceState({}, '', '/s/demo/reset-password?email=a%40b.com&token=tok');
    render(
      <AppPreferencesProvider>
        <PasswordResetPage scope="store" slug="demo" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    const newPwd = document.getElementById('resetNewPassword') as HTMLInputElement;
    const confirmPwd = document.getElementById('resetConfirmPassword') as HTMLInputElement;
    expect(newPwd.type).toBe('password');
    expect(confirmPwd.type).toBe('password');

    const toggles = screen.getAllByRole('button', { name: 'إظهار كلمة المرور' });
    expect(toggles).toHaveLength(2);

    fireEvent.click(toggles[0]);
    expect(newPwd.type).toBe('text');
    expect(confirmPwd.type).toBe('password');

    fireEvent.click(toggles[1]);
    expect(newPwd.type).toBe('text');
    expect(confirmPwd.type).toBe('text');
  });
});
