import { useState } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { PasswordResetPage } from '@/pages/PasswordResetPage';
import { PasswordInput } from './password-input';

function LangToggleButton() {
  const { toggleLang } = useAppPreferences();
  return (
    <button type="button" onClick={toggleLang}>
      Toggle Language
    </button>
  );
}

function ControlledPasswordForm({ onSubmit }: { onSubmit: () => void }) {
  const [value, setValue] = useState('SecretPass!12345');
  return (
    <form
      onSubmit={e => {
        e.preventDefault();
        onSubmit();
      }}
    >
      <label htmlFor="pwd">Password</label>
      <PasswordInput
        id="pwd"
        dir="ltr"
        value={value}
        onChange={e => setValue(e.target.value)}
      />
      <button type="submit">Submit</button>
    </form>
  );
}

describe('PasswordInput', () => {
  afterEach(() => {
    window.localStorage.clear();
  });

  it('defaults to masked password type and toggles between hidden and visible in Arabic and English', () => {
    render(
      <AppPreferencesProvider>
        <LangToggleButton />
        <label htmlFor="demo-pwd">Password</label>
        <PasswordInput id="demo-pwd" dir="ltr" defaultValue="MySecret!123" />
      </AppPreferencesProvider>
    );

    const input = screen.getByLabelText('Password') as HTMLInputElement;
    expect(input.type).toBe('password');
    expect(input.value).toBe('MySecret!123');

    const toggleAr = screen.getByRole('button', { name: 'إظهار كلمة المرور' });
    expect(toggleAr.getAttribute('type')).toBe('button');
    expect(toggleAr.getAttribute('aria-pressed')).toBe('false');

    fireEvent.click(toggleAr);
    expect(input.type).toBe('text');
    expect(input.value).toBe('MySecret!123');

    const hideAr = screen.getByRole('button', { name: 'إخفاء كلمة المرور' });
    expect(hideAr.getAttribute('aria-pressed')).toBe('true');

    // Switch to English and verify localized accessible labels update
    fireEvent.click(screen.getByRole('button', { name: 'Toggle Language' }));
    const hideEn = screen.getByRole('button', { name: 'Hide password' });
    expect(hideEn.getAttribute('aria-pressed')).toBe('true');

    fireEvent.click(hideEn);
    expect(input.type).toBe('password');
    const showEn = screen.getByRole('button', { name: 'Show password' });
    expect(showEn.getAttribute('aria-pressed')).toBe('false');
  });

  it('does not submit a parent form when toggling visibility and preserves value', () => {
    const onSubmit = vi.fn();
    render(
      <AppPreferencesProvider>
        <ControlledPasswordForm onSubmit={onSubmit} />
      </AppPreferencesProvider>
    );

    const input = screen.getByLabelText('Password') as HTMLInputElement;
    const toggle = screen.getByRole('button', { name: 'إظهار كلمة المرور' });

    fireEvent.click(toggle);
    expect(onSubmit).not.toHaveBeenCalled();
    expect(input.type).toBe('text');
    expect(input.value).toBe('SecretPass!12345');

    fireEvent.click(screen.getByRole('button', { name: 'إخفاء كلمة المرور' }));
    expect(onSubmit).not.toHaveBeenCalled();
    expect(input.type).toBe('password');
    expect(input.value).toBe('SecretPass!12345');
  });

  it('disables toggle button when input is disabled', () => {
    render(
      <AppPreferencesProvider>
        <label htmlFor="disabled-pwd">Password</label>
        <PasswordInput id="disabled-pwd" dir="ltr" disabled defaultValue="abc" />
      </AppPreferencesProvider>
    );

    const input = screen.getByLabelText('Password') as HTMLInputElement;
    const toggle = screen.getByRole('button', { name: 'إظهار كلمة المرور' }) as HTMLButtonElement;
    expect(input.disabled).toBe(true);
    expect(toggle.disabled).toBe(true);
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
