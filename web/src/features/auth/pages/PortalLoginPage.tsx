import { useState, type FormEvent } from 'react';
import {
  Activity,
  ArrowLeft,
  ArrowRight,
  Building2,
  CheckCircle2,
  KeyRound,
  Lock,
  Mail,
  ShieldCheck,
  Store,
  Users,
} from 'lucide-react';
import { apiRequest, type ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';
import { TotpCodeInput } from '@/features/auth/components/TotpCodeInput';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

export type PortalRoleKind = 'platform-admin' | 'company-owner' | 'store-member';

interface PortalLoginPageProps {
  onNavigate: (to: string) => void;
}

interface RoleMeta {
  id: PortalRoleKind;
  icon: typeof Store;
  labelAr: string;
  labelEn: string;
  badgeAr: string;
  badgeEn: string;
  titleAr: string;
  titleEn: string;
  descAr: string;
  descEn: string;
  accentGradient: string;
  scopeBadgeAr: string;
  scopeBadgeEn: string;
  highlights: Array<{
    icon: typeof Store;
    titleAr: string;
    titleEn: string;
    descAr: string;
    descEn: string;
  }>;
}

const ROLE_CONFIG: Record<PortalRoleKind, RoleMeta> = {
  'store-member': {
    id: 'store-member',
    icon: Store,
    labelAr: 'مدير / موظف متجر',
    labelEn: 'Store Team',
    badgeAr: 'بوابة تشغيل المتجر',
    badgeEn: 'STORE OPERATIONS PORTAL',
    titleAr: 'إدارة المتجر اليومية',
    titleEn: 'Store Operations Console',
    descAr: 'سجّل الدخول باستخدام معرّف متجرك لإدارة الطلبات والمنتجات والفريق ضمن صلاحيات دورك فقط.',
    descEn: 'Sign in with your store slug to manage catalog, orders, and team workflows inside your assigned store.',
    accentGradient:
      'radial-gradient(circle at 16% 18%, rgba(79, 70, 229, 0.36), transparent 54%), radial-gradient(circle at 86% 86%, rgba(14, 165, 233, 0.28), transparent 58%)',
    scopeBadgeAr: 'StoreManager / StoreStaff + TOTP',
    scopeBadgeEn: 'StoreManager / StoreStaff + TOTP',
    highlights: [
      {
        icon: Store,
        titleAr: 'عزل كامل على مستوى المتجر',
        titleEn: 'Strict Store Isolation',
        descAr: 'تقتصر الجلسة والصلاحيات على المتجر المحدد فقط دون تداخل بين المتاجر.',
        descEn: 'Session and permissions are strictly scoped to the selected store.',
      },
      {
        icon: Users,
        titleAr: 'فصل صلاحيات المدير والموظف',
        titleEn: 'Manager & Staff Separation',
        descAr: 'صلاحيات إدارة الفريق متاحة للمدير فقط، والموظف ينفّذ المهام التشغيلية المصرّح بها.',
        descEn: 'Team invitations belong to managers; staff operate within granted tasks.',
      },
      {
        icon: KeyRound,
        titleAr: 'مصادقة ثنائية إلزامية',
        titleEn: 'Mandatory MFA Protection',
        descAr: 'حماية الحساب الإداري برمز TOTP من 6 أرقام عند التفعيل.',
        descEn: 'Protected by 6-digit TOTP authenticator verification.',
      },
    ],
  },
  'company-owner': {
    id: 'company-owner',
    icon: Building2,
    labelAr: 'صاحب شركة',
    labelEn: 'Company Owner',
    badgeAr: 'بوابة إدارة الشركة',
    badgeEn: 'COMPANY GOVERNANCE PORTAL',
    titleAr: 'لوحة تحكم الشركة والمتاجر',
    titleEn: 'Company Governance Console',
    descAr: 'أدر جميع متاجر شركتك، عيّن أو استبدل مدراء المتاجر، وتابع الهيكل الإداري من مكان واحد.',
    descEn: 'Manage your company profile, create stores, and appoint or replace store managers from one console.',
    accentGradient:
      'radial-gradient(circle at 18% 16%, rgba(16, 185, 129, 0.30), transparent 52%), radial-gradient(circle at 86% 84%, rgba(79, 70, 229, 0.32), transparent 60%)',
    scopeBadgeAr: 'FoundingOwner + TOTP',
    scopeBadgeEn: 'FoundingOwner + TOTP',
    highlights: [
      {
        icon: Building2,
        titleAr: 'دخول مستقل بمعرّف الشركة',
        titleEn: 'Company-Scoped Sign In',
        descAr: 'يعمل حتى لو لم تُنشئ متجراً بعد أو كان لديك عدة متاجر تابعة للشركة.',
        descEn: 'Works with zero, one, or multiple stores under your company.',
      },
      {
        icon: Users,
        titleAr: 'تعيين واستبدال مدراء المتاجر',
        titleEn: 'Controlled Manager Appointment',
        descAr: 'استبدال ذري آمن لمدير المتجر دون ترك المتجر بلا مسؤول.',
        descEn: 'Atomic manager replacement with no management gap.',
      },
      {
        icon: Activity,
        titleAr: 'حصرية الشركة الواحدة',
        titleEn: 'Single-Company Exclusivity',
        descAr: 'هوية الشركة مرتبطة بحساب تجاري واحد مع عزل كامل عن الشركات الأخرى.',
        descEn: 'Company identities remain strictly isolated to one merchant account.',
      },
    ],
  },
  'platform-admin': {
    id: 'platform-admin',
    icon: ShieldCheck,
    labelAr: 'أدمن المنصة',
    labelEn: 'Platform Admin',
    badgeAr: 'بوابة الحوكمة المركزية',
    badgeEn: 'CENTRAL GOVERNANCE PORTAL',
    titleAr: 'لوحة تحكم إدارة المنصة',
    titleEn: 'RetailFlow Platform Console',
    descAr: 'بيئة إدارية معزولة لإنشاء الشركات، اعتماد المتاجر، ومراقبة أمان المنصة وسجل التدقيق.',
    descEn: 'Isolated workspace for company onboarding, store approvals, and platform-wide audit monitoring.',
    accentGradient:
      'radial-gradient(circle at 18% 18%, rgba(178, 116, 76, 0.32), transparent 55%), radial-gradient(circle at 86% 84%, rgba(132, 43, 59, 0.38), transparent 60%)',
    scopeBadgeAr: 'PlatformAdmin + TOTP',
    scopeBadgeEn: 'PlatformAdmin + TOTP',
    highlights: [
      {
        icon: ShieldCheck,
        titleAr: 'حوكمة الشركات والمتاجر',
        titleEn: 'Company & Store Governance',
        descAr: 'إنشاء الشركات وتعيين مالكيها، ومراجعة اعتماد المتاجر وإدارة حالتها التشغيلية.',
        descEn: 'Onboard companies, invite Founding Owners, and control store lifecycles.',
      },
      {
        icon: KeyRound,
        titleAr: 'عزل عالمي لحساب الأدمن',
        titleEn: 'Global Identity Exclusivity',
        descAr: 'حساب مسؤول المنصة منفصل كلياً ولا يجمع أي دور آخر في المتاجر أو الشركات.',
        descEn: 'Platform Admin identities are globally isolated from merchant and customer accounts.',
      },
      {
        icon: Activity,
        titleAr: 'جلسات مراقبة وسجل تدقيق',
        titleEn: 'Audited Administrative Sessions',
        descAr: 'توثيق كافة الإجراءات الحساسة لحماية عزل البيانات وسلامتها.',
        descEn: 'Every sensitive platform mutation is recorded for auditability.',
      },
    ],
  },
};

const ROLE_ORDER: PortalRoleKind[] = ['platform-admin', 'company-owner', 'store-member'];

interface StoreTeamLoginResponse {
  mfaChallengeRequired?: boolean;
  mfaChallengeType?: string;
}

interface CompanyLoginResponse {
  merchantAccountId?: string;
}

export function PortalLoginPage({ onNavigate }: PortalLoginPageProps) {
  usePlatformConsoleTheme();
  const { isAr } = useAppPreferences();

  const [roleKind, setRoleKind] = useState<PortalRoleKind>('store-member');
  const [authMode, setAuthMode] = useState<'login' | 'forgot'>('login');
  const [slug, setSlug] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  const [forgotEmail, setForgotEmail] = useState('');
  const [forgotLoading, setForgotLoading] = useState(false);
  const [forgotSubmitted, setForgotSubmitted] = useState(false);
  const [forgotMessage, setForgotMessage] = useState<string | null>(null);
  const [forgotError, setForgotError] = useState<ApiError | string | null>(null);

  const needsSlug = roleKind !== 'platform-admin';
  const activeMeta = ROLE_CONFIG[roleKind];
  const SubmitArrow = isAr ? ArrowLeft : ArrowRight;
  const BackArrow = isAr ? ArrowRight : ArrowLeft;

  function switchRole(next: PortalRoleKind) {
    setRoleKind(next);
    setError(null);
    setForgotError(null);
    setForgotSubmitted(false);
    setForgotMessage(null);
  }

  function openForgotMode() {
    setError(null);
    setForgotError(null);
    setForgotSubmitted(false);
    setForgotMessage(null);
    setForgotEmail(email.trim());
    setAuthMode('forgot');
  }

  function backToLogin() {
    setForgotError(null);
    setAuthMode('login');
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setError(null);

    const trimmedEmail = email.trim();
    const trimmedSlug = slug.trim().toLowerCase();

    if (!trimmedEmail || !password) {
      setError(isAr ? 'أدخل البريد الإلكتروني وكلمة المرور.' : 'Enter your email and password.');
      return;
    }

    if (needsSlug && !trimmedSlug) {
      setError(
        roleKind === 'company-owner'
          ? isAr
            ? 'أدخل معرّف الشركة (Company Slug).'
            : 'Enter the company slug.'
          : isAr
            ? 'أدخل معرّف المتجر (Store Slug).'
            : 'Enter the store slug.',
      );
      return;
    }

    setSubmitting(true);
    try {
      const body = {
        email: trimmedEmail,
        password,
        twoFactorCode: twoFactorCode.trim() || null,
      };

      if (roleKind === 'platform-admin') {
        await apiRequest('/api/platform/auth/login', { method: 'POST', body });
        onNavigate('/platform');
        return;
      }

      if (roleKind === 'company-owner') {
        const result = await apiRequest<CompanyLoginResponse>(
          `/api/companies/${encodeURIComponent(trimmedSlug)}/auth/login`,
          { method: 'POST', body },
        );
        const destination = result?.merchantAccountId
          ? `/company/${encodeURIComponent(result.merchantAccountId)}`
          : `/company/${encodeURIComponent(trimmedSlug)}`;
        onNavigate(destination);
        return;
      }

      const teamResult = await apiRequest<StoreTeamLoginResponse>(
        `/api/stores/${encodeURIComponent(trimmedSlug)}/merchant/auth/login`,
        { method: 'POST', body },
      );

      if (teamResult?.mfaChallengeRequired) {
        onNavigate(`/s/${encodeURIComponent(trimmedSlug)}/auth`);
        return;
      }

      onNavigate(`/s/${encodeURIComponent(trimmedSlug)}/merchant/overview`);
    } catch (err) {
      if (twoFactorCode.trim().length > 0) {
        setTwoFactorCode('');
      }
      setError(
        (err as ApiError)?.message
          ? (err as ApiError)
          : isAr
            ? 'تعذّر تسجيل الدخول. تحقق من البيانات والدور المختار.'
            : 'Sign-in failed. Verify your credentials and selected role.',
      );
    } finally {
      setSubmitting(false);
    }
  }

  async function handleForgotPassword(event: FormEvent) {
    event.preventDefault();
    setForgotError(null);

    if (roleKind === 'company-owner') {
      setForgotError(
        isAr
          ? 'استعادة كلمة مرور حساب الشركة الذاتية غير مفعّلة بعد على الخادم. تواصل مع مسؤول المنصة للمساعدة.'
          : 'Self-service password reset for Company Owner accounts is not enabled on the server yet. Please contact a Platform Admin.',
      );
      return;
    }

    const trimmedEmail = forgotEmail.trim();
    const trimmedSlug = slug.trim().toLowerCase();

    if (!trimmedEmail || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmedEmail)) {
      setForgotError(isAr ? 'أدخل بريداً إلكترونياً صالحاً.' : 'Please enter a valid email address.');
      return;
    }

    if (roleKind === 'store-member' && !trimmedSlug) {
      setForgotError(
        isAr ? 'أدخل معرّف المتجر (Store Slug) أولاً.' : 'Enter the store slug first.',
      );
      return;
    }

    setForgotLoading(true);
    try {
      const endpoint =
        roleKind === 'platform-admin'
          ? '/api/platform/auth/forgot-password'
          : `/api/stores/${encodeURIComponent(trimmedSlug)}/auth/forgot-password`;

      const res = await apiRequest<{ message?: string }>(endpoint, {
        method: 'POST',
        body: { email: trimmedEmail },
      });

      setForgotSubmitted(true);
      setForgotMessage(
        !isAr && res?.message
          ? res.message
          : isAr
            ? 'إذا كان هذا البريد مؤهلاً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور.'
            : 'If this email is eligible, password reset instructions will be sent.',
      );
    } catch (err) {
      setForgotError(err as ApiError);
    } finally {
      setForgotLoading(false);
    }
  }

  const ActiveIcon = activeMeta.icon;

  return (
    <main className="mx-auto flex min-h-[calc(100vh-76px)] max-w-5xl items-center justify-center px-3 py-5 sm:px-6 sm:py-8">
      <div className="grid w-full min-w-0 overflow-hidden rounded-[calc(var(--radius-card)+10px)] border border-border bg-card shadow-[var(--shadow-raised)] md:grid-cols-[1.02fr_1.15fr]">
        {/* Role-aware Executive Dark Context Panel */}
        <section
          aria-label={isAr ? 'معلومات بوابة الدخول' : 'Portal overview'}
          className="relative flex min-w-0 flex-col justify-between gap-6 overflow-hidden bg-[var(--sidebar-bg)] px-5 py-6 text-[var(--sidebar-fg)] transition-all duration-300 sm:p-8"
          style={{ backgroundImage: activeMeta.accentGradient }}
        >
          <div className="min-w-0 space-y-4">
            <Badge
              variant="outline"
              className="w-fit max-w-full border-[var(--sidebar-border)] bg-white/8 text-[var(--sidebar-active-fg)] backdrop-blur-xs"
            >
              <Lock className="me-1.5 size-3 shrink-0" aria-hidden="true" />
              <span>{isAr ? activeMeta.badgeAr : activeMeta.badgeEn}</span>
            </Badge>

            <div className="space-y-2">
              <h1 className="text-2xl font-bold tracking-tight text-[var(--sidebar-fg)] sm:text-[1.75rem]">
                {isAr ? activeMeta.titleAr : activeMeta.titleEn}
              </h1>
              <p className="text-sm leading-relaxed text-[var(--sidebar-muted)]">
                {isAr ? activeMeta.descAr : activeMeta.descEn}
              </p>
            </div>
          </div>

          <ul className="space-y-3.5">
            {activeMeta.highlights.map(item => {
              const Icon = item.icon;
              return (
                <li key={item.titleEn} className="flex min-w-0 items-start gap-3">
                  <span className="mt-0.5 inline-flex size-8 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-[var(--sidebar-border)] bg-white/6 text-[var(--sidebar-active-fg)]">
                    <Icon className="size-4" aria-hidden="true" />
                  </span>
                  <div className="min-w-0 space-y-0.5">
                    <p className="text-sm font-semibold text-[var(--sidebar-fg)]">
                      {isAr ? item.titleAr : item.titleEn}
                    </p>
                    <p className="text-xs leading-relaxed text-[var(--sidebar-muted)]">
                      {isAr ? item.descAr : item.descEn}
                    </p>
                  </div>
                </li>
              );
            })}
          </ul>

          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-white/10 pt-4 text-[11px] text-[var(--sidebar-muted)]">
            <span>{isAr ? 'الصلاحية المطلوبة' : 'Required Scope'}</span>
            <code
              dir="ltr"
              className="rounded-md border border-white/15 bg-white/6 px-2 py-0.5 font-mono text-[11px] text-[var(--sidebar-active-fg)]"
            >
              {isAr ? activeMeta.scopeBadgeAr : activeMeta.scopeBadgeEn}
            </code>
          </div>
        </section>

        {/* Form Panel */}
        <section className="flex min-w-0 flex-col justify-center p-5 sm:p-8">
          <div className="mx-auto w-full max-w-md space-y-5">
            <div className="flex items-start justify-between gap-3">
              <div className="space-y-1">
                <h2 className="text-xl font-bold tracking-tight text-foreground">
                  {authMode === 'forgot'
                    ? isAr
                      ? 'إعادة تعيين كلمة المرور'
                      : 'Reset Password'
                    : isAr
                      ? 'تسجيل دخول اللوحات الإدارية'
                      : 'Portal Sign In'}
                </h2>
                <p className="text-xs leading-relaxed text-muted-foreground">
                  {authMode === 'forgot'
                    ? isAr
                      ? 'أدخل بريدك الإلكتروني لإرسال تعليمات استعادة كلمة المرور.'
                      : 'Enter your email address to receive password reset instructions.'
                    : isAr
                      ? 'اختر نوع الحساب للوصول إلى لوحتك الخاصة.'
                      : 'Choose your account role to sign in to your workspace.'}
                </p>
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary">
                <ActiveIcon className="size-5" aria-hidden="true" />
              </span>
            </div>

            {/* Segmented Role Selector */}
            <div
              className="grid grid-cols-3 gap-1.5 rounded-[calc(var(--radius-control)+4px)] border border-border bg-well p-1"
              role="radiogroup"
              aria-label={isAr ? 'نوع الحساب' : 'Account type'}
            >
              {ROLE_ORDER.map(id => {
                const meta = ROLE_CONFIG[id];
                const Icon = meta.icon;
                const active = roleKind === id;
                return (
                  <button
                    key={id}
                    type="button"
                    role="radio"
                    aria-checked={active}
                    onClick={() => switchRole(id)}
                    className={`flex flex-col items-center justify-center gap-1 rounded-[var(--radius-control)] px-2 py-2 text-[11px] font-semibold transition-all sm:text-xs ${
                      active
                        ? 'bg-card text-primary shadow-sm ring-1 ring-primary/25'
                        : 'text-muted-foreground hover:bg-card/50 hover:text-foreground'
                    }`}
                  >
                    <Icon className="size-4 shrink-0" aria-hidden="true" />
                    <span className="truncate">{isAr ? meta.labelAr : meta.labelEn}</span>
                  </button>
                );
              })}
            </div>

            {authMode === 'login' ? (
              <form onSubmit={handleSubmit} className="space-y-3.5" noValidate>
                {needsSlug && (
                  <div className="space-y-1.5">
                    <Label htmlFor="portal-slug">
                      {roleKind === 'company-owner'
                        ? isAr
                          ? 'معرّف الشركة (Company Slug)'
                          : 'Company Slug'
                        : isAr
                          ? 'معرّف المتجر (Store Slug)'
                          : 'Store Slug'}
                    </Label>
                    <Input
                      id="portal-slug"
                      dir="ltr"
                      className="font-mono"
                      value={slug}
                      onChange={e => setSlug(e.target.value)}
                      placeholder={roleKind === 'company-owner' ? 'abc-company' : 'my-store'}
                      autoComplete="organization"
                      required
                    />
                  </div>
                )}

                <div className="space-y-1.5">
                  <Label htmlFor="portal-email">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                  <div className="relative" dir="ltr">
                    <Input
                      id="portal-email"
                      type="email"
                      dir="ltr"
                      className="pe-10"
                      value={email}
                      onChange={e => setEmail(e.target.value)}
                      placeholder="name@company.com"
                      autoComplete="email"
                      required
                    />
                    <Mail
                      className="pointer-events-none absolute top-1/2 end-3 size-4 -translate-y-1/2 text-muted-foreground"
                      aria-hidden="true"
                    />
                  </div>
                </div>

                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <Label htmlFor="portal-password">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                    <button
                      type="button"
                      onClick={openForgotMode}
                      className="text-xs font-medium text-primary underline-offset-4 hover:underline"
                    >
                      {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                    </button>
                  </div>
                  <PasswordInput
                    id="portal-password"
                    dir="ltr"
                    value={password}
                    onChange={e => setPassword(e.target.value)}
                    autoComplete="current-password"
                    required
                  />
                </div>

                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <Label htmlFor="portal-totp-0">
                      {isAr ? 'رمز المصادقة (TOTP)' : 'Authenticator Code (TOTP)'}
                    </Label>
                    <span className="text-[11px] text-muted-foreground">
                      {isAr ? '6 أرقام' : '6 digits'}
                    </span>
                  </div>
                  <TotpCodeInput
                    idPrefix="portal-totp"
                    value={twoFactorCode}
                    onChange={setTwoFactorCode}
                    isAr={isAr}
                    disabled={submitting}
                    autoFocus={false}
                  />
                </div>

                {error &&
                  (typeof error === 'string' ? (
                    <Alert variant="destructive" role="alert">
                      <AlertDescription>{error}</AlertDescription>
                    </Alert>
                  ) : (
                    <ApiErrorBanner error={error} />
                  ))}

                <Button type="submit" className="w-full" disabled={submitting}>
                  {submitting
                    ? isAr
                      ? 'جارٍ تسجيل الدخول...'
                      : 'Signing in...'
                    : isAr
                      ? 'تسجيل الدخول'
                      : 'Sign In'}
                  {!submitting && <SubmitArrow className="size-4" aria-hidden="true" />}
                </Button>
              </form>
            ) : (
              <form onSubmit={handleForgotPassword} className="space-y-3.5" noValidate>
                {roleKind === 'company-owner' && (
                  <Alert role="status">
                    <AlertDescription className="text-xs leading-relaxed">
                      {isAr
                        ? 'استعادة كلمة مرور صاحب الشركة الذاتية غير مفعّلة على الخادم بعد. يرجى التواصل مع مسؤول المنصة.'
                        : 'Self-service password reset for Company Owner accounts is not enabled on the server yet. Please contact a Platform Admin.'}
                    </AlertDescription>
                  </Alert>
                )}

                {roleKind === 'store-member' && (
                  <div className="space-y-1.5">
                    <Label htmlFor="portal-forgot-slug">
                      {isAr ? 'معرّف المتجر (Store Slug)' : 'Store Slug'}
                    </Label>
                    <Input
                      id="portal-forgot-slug"
                      dir="ltr"
                      className="font-mono"
                      value={slug}
                      onChange={e => setSlug(e.target.value)}
                      placeholder="my-store"
                      autoComplete="organization"
                      disabled={forgotLoading}
                      required
                    />
                  </div>
                )}

                <div className="space-y-1.5">
                  <Label htmlFor="portal-forgot-email">
                    {isAr ? 'البريد الإلكتروني' : 'Email'}
                  </Label>
                  <Input
                    id="portal-forgot-email"
                    type="email"
                    dir="ltr"
                    value={forgotEmail}
                    onChange={e => setForgotEmail(e.target.value)}
                    placeholder="name@company.com"
                    autoComplete="email"
                    disabled={forgotLoading || roleKind === 'company-owner'}
                    required
                  />
                </div>

                {forgotSubmitted && forgotMessage && (
                  <Alert role="status" className="border-emerald-500/35 bg-emerald-500/10 text-emerald-800 dark:text-emerald-200">
                    <CheckCircle2 className="size-4 text-emerald-600" aria-hidden="true" />
                    <AlertDescription>{forgotMessage}</AlertDescription>
                  </Alert>
                )}

                {forgotError &&
                  (typeof forgotError === 'string' ? (
                    <Alert variant="destructive" role="alert">
                      <AlertDescription>{forgotError}</AlertDescription>
                    </Alert>
                  ) : (
                    <ApiErrorBanner error={forgotError} />
                  ))}

                <Button
                  type="submit"
                  className="w-full"
                  disabled={forgotLoading || roleKind === 'company-owner'}
                >
                  {forgotLoading
                    ? isAr
                      ? 'جارٍ الإرسال...'
                      : 'Sending...'
                    : isAr
                      ? 'إرسال رابط إعادة التعيين'
                      : 'Send Reset Link'}
                </Button>

                <Button
                  type="button"
                  variant="ghost"
                  className="w-full"
                  onClick={backToLogin}
                  disabled={forgotLoading}
                >
                  <BackArrow className="size-4" aria-hidden="true" />
                  {isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}
                </Button>
              </form>
            )}
          </div>
        </section>
      </div>
    </main>
  );
}
