import { Suspense, lazy, useState } from 'react';
import { LayoutGrid } from 'lucide-react';
import { AppRole } from '@/api/contracts';
import { AppHeader } from '@/app/components/AppHeader';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { RouteErrorBoundary } from '@/components/shared/RouteErrorBoundary';
import { SessionRecoveryBanner } from '@/components/shared/SessionRecoveryBanner';
import { StoreFooter } from '@/components/shared/StoreFooter';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { isGenericStorefront } from '@/lib/store-brand';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';
import { PortalPage } from '@/features/portal/pages/PortalPage';
import { useStoreSession } from '@/state/store-session';
import { useSpaRouter } from './router';

const CartCheckoutPage = lazy(() =>
  import('@/features/cart/pages/CartCheckoutPage').then(m => ({ default: m.CartCheckoutPage }))
);
const CustomerOrdersPage = lazy(() =>
  import('@/features/customer-orders/pages/CustomerOrdersPage').then(m => ({ default: m.CustomerOrdersPage }))
);
const CustomerOrderDetailPage = lazy(() =>
  import('@/features/customer-orders/pages/CustomerOrderDetailPage').then(m => ({ default: m.CustomerOrderDetailPage }))
);
const EmailConfirmationPage = lazy(() =>
  import('@/features/auth/pages/EmailConfirmationPage').then(m => ({ default: m.EmailConfirmationPage }))
);
const MerchantDashboardPage = lazy(() =>
  import('@/features/merchant/pages/MerchantDashboardPage').then(m => ({ default: m.MerchantDashboardPage }))
);
const CompanyDashboardPage = lazy(() =>
  import('@/features/company/pages/CompanyDashboardPage').then(m => ({ default: m.CompanyDashboardPage }))
);
const PasswordResetPage = lazy(() =>
  import('@/features/auth/pages/PasswordResetPage').then(m => ({ default: m.PasswordResetPage }))
);
const PlatformAdminPage = lazy(() =>
  import('@/features/platform-admin/pages/PlatformAdminPage').then(m => ({ default: m.PlatformAdminPage }))
);
const StoreAuthPage = lazy(() =>
  import('@/features/auth/pages/StoreAuthPage').then(m => ({ default: m.StoreAuthPage }))
);
const PortalLoginPage = lazy(() =>
  import('@/features/auth/pages/PortalLoginPage').then(m => ({ default: m.PortalLoginPage }))
);
const AcceptInvitationPage = lazy(() =>
  import('@/features/auth/pages/AcceptInvitationPage').then(m => ({ default: m.AcceptInvitationPage }))
);
const StorefrontPage = lazy(() =>
  import('@/features/storefront/pages/StorefrontPage').then(m => ({ default: m.StorefrontPage }))
);
const SavedItemsPage = lazy(() =>
  import('@/features/storefront/pages/SavedItemsPage').then(m => ({ default: m.SavedItemsPage }))
);
const StoreCommercePages = lazy(() =>
  import('@/features/storefront/pages/StoreCommercePages').then(m => ({ default: m.StoreCommercePages }))
);
const ProductDetailsPage = lazy(() =>
  import('@/features/storefront/pages/ProductDetailsPage').then(m => ({ default: m.ProductDetailsPage }))
);

function NotFoundView({
  path,
  isAr,
  onNavigate,
}: {
  path: string;
  isAr: boolean;
  onNavigate: (to: string) => void;
}) {
  usePlatformConsoleTheme();
  return (
    <main className="mx-auto flex min-h-[calc(100vh-88px)] max-w-lg items-center justify-center p-4 sm:p-6">
      <Card className="w-full overflow-hidden pt-0 shadow-[var(--shadow-raised)]">
        <CardHeader className="rf-admin-hero rounded-none border-0 border-b border-white/10 py-6">
          <span className="rf-admin-hero__eyebrow text-[11px] font-semibold tracking-wider uppercase">
            404 — RetailFlow Console
          </span>
          <CardTitle className="text-xl text-white">
            {isAr ? 'الصفحة غير موجودة' : 'Page Not Found'}
          </CardTitle>
        </CardHeader>
        <CardContent className="space-y-4 pt-5">
          <p className="rounded-[var(--radius-control)] border border-border bg-well px-3 py-2 text-sm text-muted-foreground">
            <bdi dir="ltr">{path}</bdi>
          </p>
          <Button className="w-full" onClick={() => onNavigate('/')}>
            {isAr ? 'العودة إلى الرئيسية' : 'Back to Home'}
          </Button>
        </CardContent>
      </Card>
    </main>
  );
}

function AppShell() {
  const { isAr } = useAppPreferences();
  const { pathname, search, route, navigate } = useSpaRouter();
  const activeSlug =
    route.kind === 'storefront' ||
    route.kind === 'product-detail' ||
    route.kind === 'store-auth' ||
    route.kind === 'store-accept-invitation' ||
    route.kind === 'store-confirm-email' ||
    route.kind === 'store-reset-password' ||
    route.kind === 'cart' ||
    route.kind === 'checkout' ||
    route.kind === 'store-commerce' ||
    route.kind === 'saved-items' ||
    route.kind === 'orders' ||
    route.kind === 'order-detail' ||
    route.kind === 'merchant'
      ? route.slug
      : null;

  const session = useStoreSession(activeSlug);
  const isStoreAuthRoute =
    route.kind === 'store-auth' ||
    route.kind === 'store-accept-invitation' ||
    route.kind === 'store-confirm-email' ||
    route.kind === 'store-reset-password';
  const isStoreCustomerRoute = Boolean(activeSlug && route.kind !== 'merchant' && !isStoreAuthRoute);
  const isMinimalHeaderRoute = Boolean(
    isStoreAuthRoute || (route.kind === 'merchant' && session.user?.role !== AppRole.MerchantOwner)
  );
  const useStorefrontShell = Boolean(isStoreCustomerRoute && activeSlug && isGenericStorefront());
  const isViewportCenteredRoute =
    route.kind === 'store-confirm-email' ||
    route.kind === 'store-reset-password' ||
    route.kind === 'platform-confirm-email' ||
    route.kind === 'platform-reset-password';

  const isMerchantDashboardRoute = route.kind === 'merchant';
  const [isPlatformSignedIn, setIsPlatformSignedIn] = useState(false);

  return (
    <div className={`rf-app-shell min-h-screen bg-background text-foreground ${isStoreCustomerRoute ? 'rf-app-shell--store-customer' : ''} ${useStorefrontShell ? 'rf-app-shell--storefront' : ''} ${isMerchantDashboardRoute ? 'rf-app-shell--merchant' : ''}`}>
      <a className="rf-skip-link" href="#main-content">
        {isAr ? 'تجاوز إلى المحتوى الرئيسي' : 'Skip to main content'}
      </a>
      {!(isMerchantDashboardRoute && session.user?.role === AppRole.MerchantOwner) &&
        !(route.kind === 'platform' && isPlatformSignedIn) &&
        route.kind !== 'company' && (
        <AppHeader
          key={`header:${activeSlug ?? 'global'}`}
          slug={activeSlug ?? undefined}
          store={session.store}
          user={session.user}
          activePath={pathname}
          minimal={isMinimalHeaderRoute}
          onNavigate={navigate}
          onLogout={activeSlug ? () => void session.logout() : undefined}
        />
      )}

      <div
        id="main-content"
        tabIndex={-1}
        className={`min-w-0 outline-none ${isViewportCenteredRoute ? 'rf-viewport-centered-layout' : ''}`}
      >
        {activeSlug && session.error && (
          <div className="mx-auto max-w-7xl px-4 pt-4 sm:px-6">
            <ApiErrorBanner error={session.error} />
          </div>
        )}

        {activeSlug && (
          <SessionRecoveryBanner
            slug={activeSlug}
            authStatus={
              isStoreCustomerRoute && session.error?.status === 404 && session.authStatus === 'error'
                ? 'anonymous'
                : session.authStatus
            }
            authError={
              isStoreCustomerRoute && session.error?.status === 404
                ? null
                : session.authError
            }
            logoutError={session.logoutError}
            lastAuthenticatedSlug={session.lastAuthenticatedSlug}
            onRetrySession={session.refresh}
            onLogoutFromSlug={session.logoutFromSlug}
            onRetryLogout={session.logout}
            onDismissLogoutError={session.clearLogoutError}
            onNavigate={navigate}
          />
        )}

        {route.kind === 'portal' && <PortalPage onNavigate={navigate} />}

        <RouteErrorBoundary resetKey={pathname} isAr={isAr}>
          <Suspense
            fallback={
              <main className="mx-auto max-w-7xl p-6" role="status" aria-live="polite">
                <Skeleton className="h-24 w-full" />
              </main>
            }
          >
          {route.kind === 'platform' && (
            <PlatformAdminPage
              section={route.section}
              onNavigate={navigate}
              onAuthStateChange={setIsPlatformSignedIn}
            />
          )}

          {route.kind === 'platform-confirm-email' && (
            <EmailConfirmationPage scope="platform" onNavigate={navigate} />
          )}

          {route.kind === 'platform-reset-password' && (
            <PasswordResetPage scope="platform" onNavigate={navigate} />
          )}

          {route.kind === 'storefront' && (
            <StorefrontPage
              key={`${route.slug}:${search}`}
              slug={route.slug}
              store={session.store}
              user={session.user}
              onNavigate={navigate}
              locationSearch={search}
            />
          )}

          {route.kind === 'product-detail' && (
            <ProductDetailsPage
              key={`${route.slug}:${route.productId}`}
              slug={route.slug}
              productId={route.productId}
              store={session.store}
              user={session.user}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'saved-items' && (
            <SavedItemsPage
              key={route.slug}
              slug={route.slug}
              store={session.store}
              user={session.user}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'portal-login' && (
            <PortalLoginPage onNavigate={navigate} />
          )}

          {route.kind === 'store-auth' && (
            <StoreAuthPage
              slug={route.slug}
              previousStoreSlug={session.lastAuthenticatedSlug}
              pendingMfaChallengeType={
                session.mfaChallenge?.active ? session.mfaChallenge.mfaChallengeType : null
              }
              onMfaChallengeCleared={session.refresh}
              onLogoutFromSlug={session.logoutFromSlug}
              onAuthenticated={user => session.setUser(user)}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'store-accept-invitation' && (
            <AcceptInvitationPage slug={route.slug} onNavigate={navigate} />
          )}

          {route.kind === 'store-confirm-email' && (
            <EmailConfirmationPage scope="store" slug={route.slug} onNavigate={navigate} />
          )}

          {route.kind === 'store-reset-password' && (
            <PasswordResetPage scope="store" slug={route.slug} onNavigate={navigate} />
          )}

          {route.kind === 'cart' && (
            <CartCheckoutPage
              slug={route.slug}
              store={session.store}
              user={session.user}
              onNavigate={navigate}
              step='cart'
            />
          )}

          {route.kind === 'checkout' && (
            <CartCheckoutPage
              slug={route.slug}
              store={session.store}
              user={session.user}
              onNavigate={navigate}
              step='checkout'
            />
          )}

          {route.kind === 'store-commerce' && (
            <StoreCommercePages
              key={`${route.slug}:${route.view}:${route.entitySlug ?? ''}`}
              slug={route.slug}
              store={session.store}
              user={session.user}
              view={route.view}
              entitySlug={route.entitySlug}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'orders' && (
            <CustomerOrdersPage slug={route.slug} user={session.user} onNavigate={navigate} />
          )}

          {route.kind === 'order-detail' && (
            <CustomerOrderDetailPage
              slug={route.slug}
              orderId={route.orderId}
              user={session.user}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'merchant' && (
            <MerchantDashboardPage
              key={route.slug}
              slug={route.slug}
              section={route.section}
              store={session.store}
              user={session.user}
              authStatus={session.authStatus}
              sessionLoading={session.loading}
              onRefreshStore={session.refresh}
              onLogout={() => void session.logout()}
              onNavigate={navigate}
            />
          )}

          {route.kind === 'company' && (
            <CompanyDashboardPage
              key={route.merchantAccountId}
              merchantAccountId={route.merchantAccountId}
              section={route.section}
              onNavigate={navigate}
            />
          )}
          </Suspense>
        </RouteErrorBoundary>

        {route.kind === 'not-found' && (
          <NotFoundView path={route.path} isAr={isAr} onNavigate={navigate} />
        )}
      </div>

      {activeSlug && route.kind !== 'merchant' && !isStoreAuthRoute && (
        <StoreFooter key={`footer:${activeSlug}`} slug={activeSlug} store={session.store} onNavigate={navigate} />
      )}

      {isStoreCustomerRoute && activeSlug && session.user?.role === AppRole.MerchantOwner && (
        <a
          href={`/s/${encodeURIComponent(activeSlug)}/merchant/overview`}
          onClick={event => {
            event.preventDefault();
            navigate(`/s/${encodeURIComponent(activeSlug)}/merchant/overview`);
          }}
          className="fixed bottom-20 end-4 z-[var(--z-floating)] inline-flex min-h-11 items-center gap-2 rounded-full border border-white/15 bg-[#1a1a1a] px-4 py-2 text-xs font-semibold text-white shadow-lg transition-transform hover:scale-[1.03] hover:bg-[#303030] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[#005bd3] sm:bottom-5 sm:end-5 sm:min-h-0"
        >
          <LayoutGrid className="size-4 shrink-0" aria-hidden="true" />
          <span>{isAr ? 'العودة للوحة التاجر' : 'Back to Dashboard'}</span>
        </a>
      )}
    </div>
  );
}

export function App() {
  return (
    <AppPreferencesProvider>
      <AppShell />
    </AppPreferencesProvider>
  );
}

export default App;
