import { AppHeader } from '@/components/shared/AppHeader';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { CartCheckoutPage } from '@/pages/CartCheckoutPage';
import { CustomerOrdersPage } from '@/pages/CustomerOrdersPage';
import { EmailConfirmationPage } from '@/pages/EmailConfirmationPage';
import { MerchantDashboardPage } from '@/pages/MerchantDashboardPage';
import { PasswordResetPage } from '@/pages/PasswordResetPage';
import { PlatformAdminPage } from '@/pages/PlatformAdminPage';
import { PortalPage } from '@/pages/PortalPage';
import { StoreAuthPage } from '@/pages/StoreAuthPage';
import { StorefrontPage } from '@/pages/StorefrontPage';
import { useStoreSession } from '@/state/store-session';
import { useSpaRouter } from './router';

function AppShell() {
  const { isAr } = useAppPreferences();
  const { pathname, route, navigate } = useSpaRouter();
  const activeSlug =
    route.kind === 'storefront' ||
    route.kind === 'store-auth' ||
    route.kind === 'store-confirm-email' ||
    route.kind === 'store-reset-password' ||
    route.kind === 'cart' ||
    route.kind === 'orders' ||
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

      {route.kind === 'portal' && <PortalPage onNavigate={navigate} />}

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
          onAuthenticated={user => session.setUser(user)}
          onNavigate={navigate}
        />
      )}

      {route.kind === 'store-confirm-email' && (
        <EmailConfirmationPage scope="store" slug={route.slug} onNavigate={navigate} />
      )}

      {route.kind === 'store-reset-password' && (
        <PasswordResetPage scope="store" slug={route.slug} onNavigate={navigate} />
      )}

      {route.kind === 'cart' && (
        <CartCheckoutPage slug={route.slug} user={session.user} onNavigate={navigate} />
      )}

      {route.kind === 'orders' && (
        <CustomerOrdersPage slug={route.slug} user={session.user} onNavigate={navigate} />
      )}

      {route.kind === 'merchant' && (
        <MerchantDashboardPage
          key={route.slug}
          slug={route.slug}
          section={route.section}
          store={session.store}
          user={session.user}
          sessionLoading={session.loading}
          onNavigate={navigate}
        />
      )}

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
