import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { ApiError } from '@/api/client';
import { AppPreferencesProvider } from '@/lib/i18n';
import { SectionErrorState } from './MerchantFeedbackBanners';

function makeApiError(status: number, code: string): ApiError {
  return {
    name: 'ApiError',
    status,
    code,
    message: 'Request failed',
  } as ApiError;
}

function renderBanner(code: string) {
  return render(
    <AppPreferencesProvider>
      <SectionErrorState
        error={makeApiError(403, code)}
        slug="demo-store"
        onRetry={vi.fn()}
        onNavigate={vi.fn()}
      />
    </AppPreferencesProvider>
  );
}

describe('SectionErrorState (EO-01 error-code normalization)', () => {
  it.each(['MFA_SETUP_REQUIRED', 'mfa_setup_required', ' mfa_setup_required '])(
    'renders MFA enrollment state for %s',
    (code) => {
      renderBanner(code);
      expect(screen.getByText('مطلوب تفعيل المصادقة الثنائية (MFA)')).toBeInTheDocument();
    }
  );

  it('renders MFA verification state for lowercase mfa_verification_required', () => {
    renderBanner('mfa_verification_required');
    expect(screen.getByText('مطلوب إكمال التحقق الثنائي (TOTP)')).toBeInTheDocument();
  });

  it('renders tenant mismatch state for lowercase tenant_mismatch', () => {
    renderBanner('tenant_mismatch');
    expect(screen.getByText('غير مصرح بالوصول إلى بيانات هذا المتجر')).toBeInTheDocument();
  });

  it('falls back to generic forbidden state for unknown error codes', () => {
    renderBanner('some_other_code');
    expect(screen.getByText('ليس لديك صلاحية تنفيذ هذا الإجراء')).toBeInTheDocument();
  });
});
