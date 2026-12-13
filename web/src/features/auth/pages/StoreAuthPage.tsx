import { Login, type LoginProps } from '@/features/auth/components/Login';

export function StoreAuthPage({
  slug,
  previousStoreSlug,
  onLogoutFromSlug,
  onAuthenticated,
  onNavigate,
}: LoginProps) {
  return (
    <Login
      slug={slug}
      previousStoreSlug={previousStoreSlug}
      onLogoutFromSlug={onLogoutFromSlug}
      onAuthenticated={onAuthenticated}
      onNavigate={onNavigate}
    />
  );
}
