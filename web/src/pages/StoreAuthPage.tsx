import { Login, type LoginProps } from '@/components/auth/Login';

export function StoreAuthPage({ slug, onAuthenticated, onNavigate }: LoginProps) {
  return <Login slug={slug} onAuthenticated={onAuthenticated} onNavigate={onNavigate} />;
}
