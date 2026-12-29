import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ApiError } from '@/api/client';
import { AppRole } from '@/api/contracts';
import { AppPreferencesProvider } from '@/lib/i18n';
import { MerchantMfaFlow } from './MerchantMfaFlow';
import { Login } from './Login';
import { MerchantDashboardPage } from '@/features/merchant/pages/MerchantDashboardPage';
import { SectionErrorState } from '@/features/merchant/components/MerchantFeedbackBanners';

const mockSetupDto = {
  sharedKey: 'JBSW Y3DP EHPK 3PXP',
  authenticatorUri: 'otpauth://totp/RetailFlow%20(demo-store):merchant@demo-store.test?secret=JBSWY3DPEHPK3PXP&issuer=RetailFlow%20(demo-store)&digits=6',
  expiresAtUtc: new Date(Date.now() + 600_000).toISOString(),
};

const mockMerchantUser = {
  userId: '11111111-1111-1111-1111-111111111111',
  storeId: '22222222-2222-2222-2222-222222222222',
  email: 'merchant@demo-store.test',
  displayName: 'Demo Store Owner',
  role: AppRole.MerchantOwner,
};

const mockRecoveryCodes = [
  'AAAA-1111', 'BBBB-2222', 'CCCC-3333', 'DDDD-4444', 'EEEE-5555',
  'FFFF-6666', 'GGGG-7777', 'HHHH-8888', 'IIII-9999', 'JJJJ-0000',
];

function renderWithPrefs(ui: React.ReactNode) {
  return render(<AppPreferencesProvider>{ui}</AppPreferencesProvider>);
}

describe('MerchantMfaFlow & Auth State Machine', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('completes MFA enrollment with QR code, invalid code feedback, recovery codes acknowledgment, and dashboard redirect', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/mfa/enroll/setup')) {
        return new Response(JSON.stringify(mockSetupDto), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      if (url.endsWith('/mfa/enroll/verify')) {
        const body = JSON.parse(String(init?.body ?? '{}')) as { code?: string };
        if (body.code === '000000') {
          return new Response(
            JSON.stringify({
              status: 400,
              title: 'Invalid verification code',
              detail: 'The verification code is invalid.',
              code: 'MFA_INVALID_CODE',
            }),
            { status: 400, headers: { 'content-type': 'application/problem+json' } }
          );
        }
        return new Response(
          JSON.stringify({ user: mockMerchantUser, recoveryCodes: mockRecoveryCodes }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        );
      }
      return new Response(null, { status: 404 });
    });

    const onCompleted = vi.fn();
    renderWithPrefs(
      <MerchantMfaFlow
        slug="demo-store"
        challengeType="enrollment"
        isAr={false}
        onCompleted={onCompleted}
        onCancel={vi.fn()}
      />
    );

    await waitFor(() => {
      expect(screen.getByRole('img', { name: /Authenticator QR code/i })).toBeInTheDocument();
    });
    expect(screen.getByText('JBSW Y3DP EHPK 3PXP')).toBeInTheDocument();

    const codeInput = await screen.findByLabelText('6-digit verification code');
    expect(screen.getByText('0 of 6 digits entered')).toBeInTheDocument();

    fireEvent.paste(codeInput, { clipboardData: { getData: () => '000000' } });
    await waitFor(
      () => {
        expect(screen.getByText('6 of 6 digits entered')).toBeInTheDocument();
      },
      { timeout: 3000 }
    );
    fireEvent.click(screen.getByRole('button', { name: /Verify and Activate MFA/i }));

    await waitFor(() => {
      expect(screen.getByText(/رمز التحقق غير صحيح|The verification code is incorrect/i)).toBeInTheDocument();
    });
    await waitFor(
      () => {
        expect(screen.getByText('0 of 6 digits entered')).toBeInTheDocument();
      },
      { timeout: 3000 }
    );

    fireEvent.paste(codeInput, { clipboardData: { getData: () => '123456' } });
    await waitFor(
      () => {
        expect(screen.getByText('6 of 6 digits entered')).toBeInTheDocument();
      },
      { timeout: 3000 }
    );
    fireEvent.click(screen.getByRole('button', { name: /Verify and Activate MFA/i }));

    await waitFor(() => {
      expect(screen.getByText('AAAA-1111')).toBeInTheDocument();
    });

    const continueBtn = screen.getByRole('button', { name: /Continue to Merchant Dashboard/i });
    expect(continueBtn).toBeDisabled();

    fireEvent.click(screen.getByRole('checkbox'));
    expect(continueBtn).toBeEnabled();
    fireEvent.click(continueBtn);

    expect(onCompleted).toHaveBeenCalledWith(mockMerchantUser);
    expect(fetchMock).toHaveBeenCalled();
  });

  it('supports recovery code fallback and cancel back to login in verification flow', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/mfa/verify')) {
        const body = JSON.parse(String(init?.body ?? '{}')) as { recoveryCode?: string };
        if (body.recoveryCode === 'AAAA-1111') {
          return new Response(JSON.stringify(mockMerchantUser), {
            status: 200,
            headers: { 'content-type': 'application/json' },
          });
        }
        return new Response(
          JSON.stringify({ status: 400, detail: 'Invalid code', code: 'MFA_INVALID_CODE' }),
          { status: 400, headers: { 'content-type': 'application/problem+json' } }
        );
      }
      if (url.endsWith('/mfa/cancel')) {
        return new Response(null, { status: 204 });
      }
      return new Response(null, { status: 404 });
    });

    const onCompleted = vi.fn();
    const onCancel = vi.fn();
    renderWithPrefs(
      <MerchantMfaFlow
        slug="demo-store"
        challengeType="verification"
        isAr={false}
        onCompleted={onCompleted}
        onCancel={onCancel}
      />
    );

    fireEvent.click(screen.getByRole('button', { name: /Use a recovery code instead/i }));
    fireEvent.change(screen.getByLabelText(/Recovery Code/i), { target: { value: 'AAAA-1111' } });
    fireEvent.click(screen.getByRole('button', { name: /Verify & Sign In/i }));

    await waitFor(() => {
      expect(onCompleted).toHaveBeenCalledWith(mockMerchantUser);
    });

    fireEvent.click(screen.getByRole('button', { name: /Back to Sign In/i }));
    await waitFor(() => {
      expect(onCancel).toHaveBeenCalled();
    });
  });

  it('restores pending MFA verification challenge across page refresh in Login', () => {
    renderWithPrefs(
      <Login
        slug="demo-store"
        pendingMfaChallengeType="verification"
        onAuthenticated={vi.fn()}
        onNavigate={vi.fn()}
      />
    );

    expect(screen.getByLabelText('رمز التحقق المكون من 6 أرقام')).toBeInTheDocument();
  });

  it('prevents MerchantDashboardPage from loading merchant data while MFA is incomplete', () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch');
    renderWithPrefs(
      <MerchantDashboardPage
        slug="demo-store"
        section="overview"
        user={null}
        authStatus="mfa-enrollment-required"
        onNavigate={vi.fn()}
      />
    );

    expect(screen.getByText(/مطلوب تفعيل المصادقة الثنائية/i)).toBeInTheDocument();
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it('distinguishes MFA_SETUP_REQUIRED, TENANT_MISMATCH, and FORBIDDEN in SectionErrorState', () => {
    const onNavigate = vi.fn();
    const mfaErr = new ApiError(403, { status: 403, code: 'MFA_SETUP_REQUIRED' });
    const { rerender } = renderWithPrefs(
      <SectionErrorState
        error={mfaErr}
        slug="demo-store"
        onRetry={vi.fn()}
        onNavigate={onNavigate}
      />
    );
    expect(screen.getByText('مطلوب تفعيل المصادقة الثنائية (MFA)')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'إكمال المصادقة الثنائية' })).toBeInTheDocument();

    const tenantErr = new ApiError(403, { status: 403, code: 'TENANT_MISMATCH' });
    rerender(
      <AppPreferencesProvider>
        <SectionErrorState
          error={tenantErr}
          slug="demo-store"
          onRetry={vi.fn()}
          onNavigate={onNavigate}
        />
      </AppPreferencesProvider>
    );
    expect(screen.getByText('غير مصرح بالوصول إلى بيانات هذا المتجر')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'إكمال المصادقة الثنائية' })).not.toBeInTheDocument();
  });
});
