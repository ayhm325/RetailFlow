import { Suspense, lazy } from 'react';
import { AppHeader } from '@/components/shared/AppHeader';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { SessionRecoveryBanner } from '@/components/shared/SessionRecoveryBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { PortalPage } from '@/pages/PortalPage';
import { useStoreSession } from '@/state/store-session';
import { useSpaRouter } from './router';

const CartCheckoutPage = lazy(() =>
  import('@/pages/CartCheckoutPage').then(m => ({ default: m.CartCheckoutPage }))
);
const CustomerOrdersPage = lazy(() =>
  import('@/pages/CustomerOrdersPage').then(m => ({ default: m.CustomerOrdersPage }))
);
const CustomerOrderDetailPage = lazy(() =>
  import('@/pages/CustomerOrderDetailPage').then(m => ({ default: m.CustomerOrderDetailPage }))
);
const EmailConfirmationPage = lazy(() =>
  import('@/pages/EmailConfirmationPage').then(m => ({ default: m.EmailConfirmationPage }))
);
const MerchantDashboardPage = lazy(() =>
  import('@/pages/MerchantDashboardPage').then(m => ({ default: m.MerchantDashboardPage }))
);
const PasswordResetPage = lazy(() =>
  import('@/pages/PasswordResetPage').then(m => ({ default: m.PasswordResetPage }))
);
const PlatformAdminPage = lazy(() =>
  import('@/pages/PlatformAdminPage').then(m => ({ default: m.PlatformAdminPage }))
);
const StoreAuthPage = lazy(() =>
  import('@/pages/StoreAuthPage').then(m => ({ default: m.StoreAuthPage }))
);
const AcceptInvitationPage = lazy(() =>
  import('@/pages/AcceptInvitationPage').then(m => ({ default: m.AcceptInvitationPage }))
);
const StorefrontPage = lazy(() =>
  import('@/pages/StorefrontPage').then(m => ({ default: m.StorefrontPage }))
);

function AppShell() {
  const { isAr } = useAppPreferences();
  const { pathname, route, navigate } = useSpaRouter();
  const activeSlug =
    route.kind === 'storefront' ||
    route.kind === 'store-auth' ||
    route.kind === 'store-accept-invitation' ||
    route.kind === 'store-confirm-email' ||
    route.kind === 'store-reset-password' ||
    route.kind === 'cart' ||
    route.kind === 'orders' ||
    route.kind === 'order-detail' ||
    route.kind === 'merchant'
      ? route.slug
      : null;

  const session = useStoreSession(activeSlug);

  return (
    <div className="min-h-screen bg-background text-foreground">
      <AppHeader
        slug={activeSlug ?? undefined}
        store={session.store}
        user={session.user}
        activePath={pathname}
        onNavigate={navigate}
        onLogout={activeSlug ? () => void session.logout() : undefined}
      />

      {activeSlug && session.error && (
        <div className="mx-auto max-w-7xl px-4 pt-4 sm:px-6">
          <ApiErrorBanner error={session.error} />
        </div>
      )}

      {activeSlug && (
        <SessionRecoveryBanner
          slug={activeSlug}
          authStatus={session.authStatus}
          authError={session.authError}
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

      <Suspense
        fallback={
          <main className="mx-auto max-w-7xl p-6" role="status" aria-live="polite">
            <Skeleton className="h-24 w-full" />
          </main>
        }
      >
        {route.kind === 'platform' && <PlatformAdminPage />}

        {route.kind === 'platform-confirm-email' && (
          <EmailConfirmationPage scope="platform" onNavigate={navigate} />
        )}

        {route.kind === 'platform-reset-password' && (
          <PasswordResetPage scope="platform" onNavigate={navigate} />
        )}

        {route.kind === 'storefront' && (
          <StorefrontPage
            slug={route.slug}
            store={session.store}
            user={session.user}
            onNavigate={navigate}
          />
        )}

        {route.kind === 'store-auth' && (
          <StoreAuthPage
            slug={route.slug}
            previousStoreSlug={session.lastAuthenticatedSlug}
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
            sessionLoading={session.loading}
            onRefreshStore={session.refresh}
            onNavigate={navigate}
          />
        )}
      </Suspense>

      {route.kind === 'not-found' && (
        <main className="mx-auto max-w-lg p-6">
          <Card>
            <CardHeader>
              <CardTitle>{isAr ? 'الصفحة غير موجودة' : 'Page Not Found'}</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              <p className="text-sm text-muted-foreground">
                <bdi dir="ltr">{route.path}</bdi>
              </p>
              <Button onClick={() => navigate('/')}>
                {isAr ? 'العودة إلى الرئيسية' : 'Back to Home'}
              </Button>
            </CardContent>
          </Card>
        </main>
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
