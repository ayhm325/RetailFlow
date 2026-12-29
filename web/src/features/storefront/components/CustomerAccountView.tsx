import { useEffect, useState, type FormEvent } from 'react';
import {
  CheckCircle2,
  ChevronRight,
  ClipboardList,
  GitCompareArrows,
  Globe,
  Heart,
  KeyRound,
  LockKeyhole,
  LogOut,
  Mail,
  Package,
  ShieldCheck,
  ShoppingBag,
  Sparkles,
  Truck,
  UserRound,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import { AppRole, type AuthenticatedUserDto, type OrderDto } from '@/api/contracts';
import { customerApi, storeAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { Badge } from '@/components/ui/badge';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { Card, CardContent } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';
import { useCompareProducts } from '@/features/storefront/state/compare-products';
import { useSavedProducts } from '@/features/storefront/state/saved-products';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';

interface CustomerAccountViewProps {
  slug: string;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

interface ActiveSessionItem {
  sessionId: string;
  storeId: string | null;
  createdAtUtc: string;
  lastSeenAtUtc: string;
  expiresAtUtc: string;
}

type AccountTab = 'overview' | 'profile' | 'security';

function resolveTab(): AccountTab {
  if (typeof window === 'undefined') return 'overview';
  const raw = new URLSearchParams(window.location.search).get('tab');
  if (raw === 'profile' || raw === 'security') return raw;
  return 'overview';
}

export function CustomerAccountView({ slug, user, onNavigate }: CustomerAccountViewProps) {
  const { isAr, locale, toggleLang } = useAppPreferences();
  const basePath = `/s/${encodeURIComponent(slug)}`;
  const activeTab = resolveTab();

  const saved = useSavedProducts(slug, user);
  const compared = useCompareProducts(slug);

  const [ordersTotal, setOrdersTotal] = useState<number | null>(null);
  const [latestOrder, setLatestOrder] = useState<OrderDto | null>(null);

  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [changingPassword, setChangingPassword] = useState(false);
  const [passwordError, setPasswordError] = useState<ApiError | null>(null);
  const [passwordValidationError, setPasswordValidationError] = useState<string | null>(null);
  const [passwordSuccess, setPasswordSuccess] = useState<string | null>(null);

  const [sessions, setSessions] = useState<ActiveSessionItem[]>([]);
  const [sessionsLoading, setSessionsLoading] = useState(false);
  const [revokingSessions, setRevokingSessions] = useState(false);
  const [sessionsNotice, setSessionsNotice] = useState<string | null>(null);
  const [sessionsError, setSessionsError] = useState<ApiError | null>(null);

  useEffect(() => {
    if (!user || user.role !== AppRole.Customer) return;
    const controller = new AbortController();
    customerApi
      .getOrders(slug, 1, 1, controller.signal)
      .then(result => {
        if (controller.signal.aborted) return;
        setOrdersTotal(result.totalCount);
        setLatestOrder(result.items[0] ?? null);
      })
      .catch(() => {
        if (controller.signal.aborted) return;
        setOrdersTotal(null);
      });
    return () => controller.abort();
  }, [slug, user]);

  useEffect(() => {
    if (!user || activeTab !== 'security') return;
    const controller = new AbortController();
    Promise.resolve()
      .then(() => {
        if (controller.signal.aborted) return null;
        setSessionsLoading(true);
        setSessionsError(null);
        return storeAuthApi.getSessions(slug, controller.signal);
      })
      .then(list => {
        if (list && !controller.signal.aborted) {
          setSessions(list);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) {
          setSessionsError(err as ApiError);
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setSessionsLoading(false);
        }
      });
    return () => controller.abort();
  }, [slug, user, activeTab]);

  if (!user) {
    return (
      <main className="rf-commerce-page mx-auto">
        <StoreBreadcrumbs slug={slug} current={isAr ? 'حسابي' : 'My account'} onNavigate={onNavigate} />
        <header className="rf-commerce-heading">
          <div className="rf-commerce-heading__copy">
            <span className="rf-commerce-eyebrow">CUSTOMER AREA</span>
            <h1>{isAr ? 'مرحباً بك' : 'Welcome back'}</h1>
            <p>{isAr ? 'سجّل الدخول لإدارة طلباتك ومعلومات حسابك.' : 'Sign in to manage your orders and account information.'}</p>
          </div>
        </header>
        <Card className="rf-commerce-account-guest">
          <CardContent>
            <span><UserRound className="size-8" /></span>
            <h2>{isAr ? 'حساب Storefront الخاص بك' : 'Your Storefront account'}</h2>
            <p>{isAr ? 'تابع مشترياتك واحتفظ بقائمة المنتجات التي تهمك.' : 'Keep track of purchases and save products you are interested in.'}</p>
            <Button onClick={() => onNavigate(`${basePath}/auth`)}>
              {isAr ? 'تسجيل الدخول أو إنشاء حساب' : 'Sign in or create account'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  const handleChangePassword = async (event: FormEvent) => {
    event.preventDefault();
    setPasswordError(null);
    setPasswordValidationError(null);
    setPasswordSuccess(null);

    if (!currentPassword || !newPassword || !confirmPassword) {
      setPasswordValidationError(isAr ? 'يرجى تعبئة جميع حقول كلمة المرور.' : 'Please fill in all password fields.');
      return;
    }
    if (newPassword.length < 8) {
      setPasswordValidationError(isAr ? 'يجب أن تتكون كلمة المرور الجديدة من 8 أحرف على الأقل.' : 'New password must be at least 8 characters long.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setPasswordValidationError(isAr ? 'كلمة المرور الجديدة وتأكيدها غير متطابقين.' : 'New password and confirmation do not match.');
      return;
    }

    setChangingPassword(true);
    try {
      await storeAuthApi.changePassword(slug, { currentPassword, newPassword });
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      setPasswordSuccess(isAr ? 'تم تحديث كلمة المرور بنجاح.' : 'Your password has been updated.');
    } catch (err) {
      setPasswordError(err as ApiError);
    } finally {
      setChangingPassword(false);
    }
  };

  const handleRevokeAllSessions = async () => {
    setRevokingSessions(true);
    setSessionsError(null);
    setSessionsNotice(null);
    try {
      const result = await storeAuthApi.revokeAllSessions(slug);
      setSessionsNotice(
        isAr
          ? `تم إنهاء ${formatNumber(result.revokedCount, locale)} جلسة نشطة.`
          : `Signed out ${formatNumber(result.revokedCount, locale)} active session(s).`,
      );
      const refreshed = await storeAuthApi.getSessions(slug);
      setSessions(refreshed);
    } catch (err) {
      setSessionsError(err as ApiError);
    } finally {
      setRevokingSessions(false);
    }
  };

  const breadcrumbLabel =
    activeTab === 'profile'
      ? (isAr ? 'الملف الشخصي' : 'Profile')
      : activeTab === 'security'
        ? (isAr ? 'الأمان' : 'Security')
        : (isAr ? 'حسابي' : 'My account');

  const initial = (user.displayName?.trim().slice(0, 1) || user.email.slice(0, 1) || 'A').toUpperCase();

  return (
    <main className="rf-commerce-page mx-auto">
      <StoreBreadcrumbs slug={slug} current={breadcrumbLabel} onNavigate={onNavigate} />
      <header className="rf-commerce-heading">
        <div className="rf-commerce-heading__copy">
          <span className="rf-commerce-eyebrow">CUSTOMER ACCOUNT</span>
          <h1>{isAr ? `أهلاً، ${user.displayName}` : `Hello, ${user.displayName}`}</h1>
          <p>
            {activeTab === 'profile'
              ? (isAr ? 'استعرض معلومات حسابك وتفضيلات التسوق والواجهة.' : 'Review your account identity and shopping preferences.')
              : activeTab === 'security'
                ? (isAr ? 'أدِر كلمة المرور والجلسات النشطة لحماية حسابك.' : 'Manage your password and active sessions to protect your account.')
                : (isAr ? 'إدارة حسابك وطلباتك وقوائمك من لوحة واحدة.' : 'Manage your account, orders, and lists in one place.')}
          </p>
        </div>
      </header>

      <div className="rf-account-hub">
        <aside className="rf-account-hub__sidebar">
          <section className="rf-commerce-profile-card">
            <div className="rf-commerce-profile-card__avatar">{initial}</div>
            <div className="min-w-0 flex-1">
              <h2>{user.displayName}</h2>
              <p className="truncate">{user.email}</p>
              <Badge variant="success">{isAr ? 'حساب عميل' : 'Customer account'}</Badge>
            </div>
          </section>

          <nav className="rf-account-hub__nav" aria-label={isAr ? 'أقسام الحساب' : 'Account sections'}>
            <button
              type="button"
              className={activeTab === 'overview' ? 'is-active' : ''}
              onClick={() => onNavigate(`${basePath}/account`)}
            >
              <Sparkles className="size-4" />
              <span>{isAr ? 'حسابي (نظرة عامة)' : 'Account overview'}</span>
              <ChevronRight className="size-4 rtl:rotate-180" />
            </button>
            <button
              type="button"
              className={activeTab === 'profile' ? 'is-active' : ''}
              onClick={() => onNavigate(`${basePath}/account?tab=profile`)}
            >
              <UserRound className="size-4" />
              <span>{isAr ? 'الملف الشخصي' : 'Profile'}</span>
              <ChevronRight className="size-4 rtl:rotate-180" />
            </button>
            <button
              type="button"
              className={activeTab === 'security' ? 'is-active' : ''}
              onClick={() => onNavigate(`${basePath}/account?tab=security`)}
            >
              <ShieldCheck className="size-4" />
              <span>{isAr ? 'الأمان وكلمة المرور' : 'Security & password'}</span>
              <ChevronRight className="size-4 rtl:rotate-180" />
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/orders`)}
            >
              <ClipboardList className="size-4" />
              <span>{isAr ? 'طلباتي' : 'My orders'}</span>
              <ChevronRight className="size-4 rtl:rotate-180" />
            </button>
          </nav>
        </aside>

        <div className="rf-account-hub__content">
          {activeTab === 'overview' && (
            <>
              <div className="rf-account-stats">
                <button type="button" className="rf-account-stat" onClick={() => onNavigate(`${basePath}/orders`)}>
                  <span className="rf-account-stat__icon"><ShoppingBag className="size-5" /></span>
                  <div>
                    <small>{isAr ? 'طلباتي' : 'My orders'}</small>
                    <strong>{ordersTotal !== null ? formatNumber(ordersTotal, locale) : '—'}</strong>
                  </div>
                </button>
                <button type="button" className="rf-account-stat" onClick={() => onNavigate(`${basePath}/saved`)}>
                  <span className="rf-account-stat__icon"><Heart className="size-5" /></span>
                  <div>
                    <small>{isAr ? 'المنتجات المحفوظة' : 'Saved items'}</small>
                    <strong>{formatNumber(saved.count, locale)}</strong>
                  </div>
                </button>
                <button type="button" className="rf-account-stat" onClick={() => onNavigate(`${basePath}/compare`)}>
                  <span className="rf-account-stat__icon"><GitCompareArrows className="size-5" /></span>
                  <div>
                    <small>{isAr ? 'قائمة المقارنة' : 'Compare list'}</small>
                    <strong>{formatNumber(compared.count, locale)}</strong>
                  </div>
                </button>
              </div>

              <section className="rf-account-panel">
                <div className="rf-account-panel__head">
                  <div>
                    <h3>{isAr ? 'أحدث طلب' : 'Latest order'}</h3>
                    <p>{isAr ? 'متابعة سريعة لآخر عملية شراء قمت بها.' : 'Quick look at your most recent purchase.'}</p>
                  </div>
                  <Button variant="outline" size="sm" onClick={() => onNavigate(`${basePath}/orders`)}>
                    {isAr ? 'كل الطلبات' : 'All orders'}
                  </Button>
                </div>
                {latestOrder ? (
                  <div className="rf-account-latest-order">
                    <div className="space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <strong className="text-sm font-bold"><bdi>{latestOrder.orderNumber}</bdi></strong>
                        <Badge variant="secondary" className="tabular-nums">
                          {formatDateTime(new Date(latestOrder.createdAtUtc), locale, {
                            dateStyle: 'medium',
                          })}
                        </Badge>
                      </div>
                      <p className="text-xs text-muted-foreground">
                        {isAr ? `${latestOrder.items.length} منتج` : `${latestOrder.items.length} item(s)`} •{' '}
                        {formatMoneyAmount(latestOrder.total, locale, latestOrder.currencyCode)}
                      </p>
                    </div>
                    <Button size="sm" onClick={() => onNavigate(`${basePath}/orders`)}>
                      {isAr ? 'عرض التفاصيل' : 'View details'}
                    </Button>
                  </div>
                ) : (
                  <div className="rf-account-empty-row">
                    <Package className="size-5 text-muted-foreground" />
                    <span>{isAr ? 'لم تقم بأي طلبات حتى الآن.' : 'You have not placed any orders yet.'}</span>
                    <Button size="sm" variant="outline" onClick={() => onNavigate(`${basePath}/shop`)}>
                      {isAr ? 'تصفح المنتجات' : 'Browse products'}
                    </Button>
                  </div>
                )}
              </section>

              <div className="rf-commerce-account-links">
                <button type="button" onClick={() => onNavigate(`${basePath}/orders`)}><span><ClipboardList /></span><b>{isAr ? 'طلباتي' : 'My orders'}</b><small>{isAr ? 'عرض سجل الطلبات وتتبع حالتها' : 'Review order history and status'}</small><ChevronRight className="rtl:rotate-180" /></button>
                <button type="button" onClick={() => onNavigate(`${basePath}/saved`)}><span><Heart /></span><b>{isAr ? 'المفضلة' : 'Wishlist'}</b><small>{isAr ? 'المنتجات التي حفظتها' : 'Products you saved for later'}</small><ChevronRight className="rtl:rotate-180" /></button>
                <button type="button" onClick={() => onNavigate(`${basePath}/compare`)}><span><GitCompareArrows /></span><b>{isAr ? 'المقارنة' : 'Compare list'}</b><small>{isAr ? 'مقارنة المنتجات المحفوظة' : 'Compare selected products'}</small><ChevronRight className="rtl:rotate-180" /></button>
                <button type="button" onClick={() => onNavigate(`${basePath}/track`)}><span><Truck /></span><b>{isAr ? 'تتبع طلب' : 'Track an order'}</b><small>{isAr ? 'التحقق من حالة طلب باستخدام رقمه' : 'Check an order using its number'}</small><ChevronRight className="rtl:rotate-180" /></button>
              </div>
            </>
          )}

          {activeTab === 'profile' && (
            <>
              <section className="rf-account-panel">
                <div className="rf-account-panel__head">
                  <div>
                    <h3>{isAr ? 'معلومات الملف الشخصي' : 'Profile information'}</h3>
                    <p>{isAr ? 'البيانات الأساسية المرتبطة بحسابك في المتجر.' : 'Core identity details linked to your store account.'}</p>
                  </div>
                  <Badge variant="success">{isAr ? 'حساب مفعّل' : 'Verified'}</Badge>
                </div>

                <dl className="rf-account-details-grid">
                  <div>
                    <dt><UserRound className="size-4" />{isAr ? 'الاسم المعروض' : 'Display name'}</dt>
                    <dd>{user.displayName}</dd>
                  </div>
                  <div>
                    <dt><Mail className="size-4" />{isAr ? 'البريد الإلكتروني' : 'Email address'}</dt>
                    <dd><bdi dir="ltr">{user.email}</bdi></dd>
                  </div>
                  <div>
                    <dt><ShieldCheck className="size-4" />{isAr ? 'نوع الحساب' : 'Account role'}</dt>
                    <dd>{isAr ? 'حساب عميل' : 'Customer'}</dd>
                  </div>
                  <div>
                    <dt><ShoppingBag className="size-4" />{isAr ? 'المتجر' : 'Store'}</dt>
                    <dd><bdi dir="ltr">{slug}</bdi></dd>
                  </div>
                </dl>
              </section>

              <section className="rf-account-panel">
                <div className="rf-account-panel__head">
                  <div>
                    <h3>{isAr ? 'تفضيلات الواجهة والنشاط' : 'Preferences & activity'}</h3>
                    <p>{isAr ? 'تحكم في لغة العرض واستعرض ملخص نشاطك.' : 'Manage your display language and saved activity.'}</p>
                  </div>
                </div>

                <div className="rf-account-pref-row">
                  <div className="flex items-center gap-3">
                    <span className="rf-account-stat__icon"><Globe className="size-5" /></span>
                    <div>
                      <strong className="block text-sm font-bold">{isAr ? 'لغة المتجر' : 'Storefront language'}</strong>
                      <span className="text-xs text-muted-foreground">{isAr ? 'اللغة الحالية: العربية' : 'Current language: English'}</span>
                    </div>
                  </div>
                  <Button type="button" variant="outline" size="sm" onClick={toggleLang}>
                    {isAr ? 'التبديل إلى English' : 'Switch to العربية'}
                  </Button>
                </div>

                <div className="rf-account-activity-strip">
                  <button type="button" onClick={() => onNavigate(`${basePath}/orders`)}>
                    <span>{isAr ? 'الطلبات' : 'Orders'}</span>
                    <strong>{ordersTotal !== null ? formatNumber(ordersTotal, locale) : '—'}</strong>
                  </button>
                  <button type="button" onClick={() => onNavigate(`${basePath}/saved`)}>
                    <span>{isAr ? 'المحفوظات' : 'Saved'}</span>
                    <strong>{formatNumber(saved.count, locale)}</strong>
                  </button>
                  <button type="button" onClick={() => onNavigate(`${basePath}/compare`)}>
                    <span>{isAr ? 'المقارنة' : 'Compare'}</span>
                    <strong>{formatNumber(compared.count, locale)}</strong>
                  </button>
                </div>
              </section>
            </>
          )}

          {activeTab === 'security' && (
            <>
              <section className="rf-account-panel">
                <div className="rf-account-panel__head">
                  <div>
                    <h3>{isAr ? 'تغيير كلمة المرور' : 'Change password'}</h3>
                    <p>{isAr ? 'استخدم كلمة مرور قوية لا تقل عن 8 أحرف لحماية حسابك.' : 'Use a strong password of at least 8 characters to keep your account safe.'}</p>
                  </div>
                  <span className="rf-account-stat__icon"><KeyRound className="size-5" /></span>
                </div>

                <ApiErrorBanner error={passwordError} />
                {passwordValidationError && (
                  <Alert variant="destructive">
                    <AlertDescription className="text-xs font-medium text-destructive">
                      {passwordValidationError}
                    </AlertDescription>
                  </Alert>
                )}
                {passwordSuccess && (
                  <Alert variant="success" role="status">
                    <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
                    <AlertDescription className="text-xs font-semibold text-ok-ink">
                      {passwordSuccess}
                    </AlertDescription>
                  </Alert>
                )}

                <form onSubmit={handleChangePassword} className="rf-account-password-form">
                  <div className="space-y-1.5">
                    <Label htmlFor="accountCurrentPassword">{isAr ? 'كلمة المرور الحالية' : 'Current password'}</Label>
                    <PasswordInput
                      id="accountCurrentPassword"
                      autoComplete="current-password"
                      value={currentPassword}
                      onChange={e => setCurrentPassword(e.target.value)}
                    />
                  </div>
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label htmlFor="accountNewPassword">{isAr ? 'كلمة المرور الجديدة' : 'New password'}</Label>
                      <PasswordInput
                        id="accountNewPassword"
                        autoComplete="new-password"
                        value={newPassword}
                        onChange={e => setNewPassword(e.target.value)}
                      />
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor="accountConfirmPassword">{isAr ? 'تأكيد كلمة المرور الجديدة' : 'Confirm new password'}</Label>
                      <PasswordInput
                        id="accountConfirmPassword"
                        autoComplete="new-password"
                        value={confirmPassword}
                        onChange={e => setConfirmPassword(e.target.value)}
                      />
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                    <Button type="submit" disabled={changingPassword}>
                      <LockKeyhole className="size-4" />
                      {changingPassword
                        ? (isAr ? 'جارٍ التحديث...' : 'Updating...')
                        : (isAr ? 'تحديث كلمة المرور' : 'Update password')}
                    </Button>
                    <Button type="button" variant="ghost" size="sm" onClick={() => onNavigate(`${basePath}/reset-password`)}>
                      {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                    </Button>
                  </div>
                </form>
              </section>

              <section className="rf-account-panel">
                <div className="rf-account-panel__head">
                  <div>
                    <h3>{isAr ? 'الجلسات النشطة' : 'Active sessions'}</h3>
                    <p>{isAr ? 'راقب الأجهزة المسجّل دخولها حالياً على حسابك.' : 'Review devices currently signed in to your account.'}</p>
                  </div>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    disabled={revokingSessions || sessionsLoading}
                    onClick={handleRevokeAllSessions}
                  >
                    <LogOut className="size-4" />
                    {revokingSessions
                      ? (isAr ? 'جارٍ الإنهاء...' : 'Signing out...')
                      : (isAr ? 'إنهاء جميع الجلسات' : 'Revoke all sessions')}
                  </Button>
                </div>

                <ApiErrorBanner error={sessionsError} />
                {sessionsNotice && (
                  <Alert variant="success" role="status">
                    <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
                    <AlertDescription className="text-xs font-semibold text-ok-ink">
                      {sessionsNotice}
                    </AlertDescription>
                  </Alert>
                )}

                {sessionsLoading ? (
                  <div aria-busy="true" className="space-y-2 py-1">
                    <span className="sr-only">{isAr ? 'جارٍ تحميل الجلسات...' : 'Loading sessions...'}</span>
                    <Skeleton className="h-12 w-full" />
                    <Skeleton className="h-12 w-full" />
                  </div>
                ) : sessions.length === 0 ? (
                  <p className="text-xs text-muted-foreground">{isAr ? 'لا توجد جلسات نشطة مسجلة.' : 'No active sessions found.'}</p>
                ) : (
                  <div className="rf-account-sessions-list">
                    {sessions.map((session, index) => (
                      <div key={session.sessionId} className="rf-account-session-item">
                        <div className="space-y-0.5">
                          <strong className="text-xs font-bold">
                            {isAr ? `جلسة #${index + 1}` : `Session #${index + 1}`}
                          </strong>
                          <p className="text-[11px] text-muted-foreground">
                            {isAr ? 'آخر نشاط:' : 'Last seen:'}{' '}
                            <span className="tabular-nums">
                              {formatDateTime(new Date(session.lastSeenAtUtc), locale)}
                            </span>
                          </p>
                        </div>
                        <span className="text-[11px] text-muted-foreground">
                          {isAr ? 'تنتهي:' : 'Expires:'}{' '}
                          <span className="tabular-nums">
                            {formatDateTime(new Date(session.expiresAtUtc), locale, { dateStyle: 'short' })}
                          </span>
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </section>
            </>
          )}
        </div>
      </div>
    </main>
  );
}
