import { Login, type LoginProps } from '@/features/auth/components/Login';

export function StoreAuthPage({
  slug,
  previousStoreSlug,
  pendingMfaChallengeType,
  onMfaChallengeCleared,
  onLogoutFromSlug,
  onAuthenticated,
  onNavigate,
}: LoginProps) {
  return (
    <Login
      slug={slug}
      previousStoreSlug={previousStoreSlug}
      pendingMfaChallengeType={pendingMfaChallengeType}
      onMfaChallengeCleared={onMfaChallengeCleared}
      onLogoutFromSlug={onLogoutFromSlug}
      onAuthenticated={onAuthenticated}
      onNavigate={onNavigate}
    />
  );
}
