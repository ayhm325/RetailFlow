import { useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { AuthenticatedUserDto } from '@/api/contracts';
import { storeAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useAppPreferences } from '@/lib/app-preferences';

interface StoreAuthPageProps {
  slug: string;
  onAuthenticated: (user: AuthenticatedUserDto) => void;
  onNavigate: (to: string) => void;
}

export function StoreAuthPage({ slug, onAuthenticated, onNavigate }: StoreAuthPageProps) {
  const { isAr } = useAppPreferences();
  const [loginEmail, setLoginEmail] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [regName, setRegName] = useState('');
  const [regEmail, setRegEmail] = useState('');
  const [regPassword, setRegPassword] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  const handleLogin = async (e: FormEvent) => {
    e.preventDefault();
    if (!loginEmail.trim() || !loginPassword) {
      setError(isAr ? 'البريد الإلكتروني وكلمة المرور مطلوبان.' : 'Email and password are required.');
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const user = await storeAuthApi.login(slug, {
        email: loginEmail.trim(),
        password: loginPassword,
        twoFactorCode: twoFactorCode.trim() || undefined,
      });
      onAuthenticated(user);
      onNavigate(`/s/${encodeURIComponent(slug)}`);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  const handleRegister = async (e: FormEvent) => {
    e.preventDefault();
    if (!regName.trim() || !regEmail.trim() || !regPassword) {
      setError(
        isAr
          ? 'الاسم والبريد الإلكتروني وكلمة المرور مطلوبة.'
          : 'Display name, email, and password are required.'
      );
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const user = await storeAuthApi.register(slug, {
        displayName: regName.trim(),
        email: regEmail.trim(),
        password: regPassword,
      });
      onAuthenticated(user);
      onNavigate(`/s/${encodeURIComponent(slug)}`);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="mx-auto flex min-h-[calc(100vh-72px)] max-w-md items-center justify-center p-4 sm:p-6">
      <Card className="w-full">
        <CardHeader>
          <CardTitle>{isAr ? 'حساب المتجر' : 'Store Account'}</CardTitle>
          <CardDescription>
            {isAr ? 'المتجر:' : 'Store:'} <bdi dir="ltr">{slug}</bdi>
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <ApiErrorBanner error={error} />

          <Tabs defaultValue="login">
            <TabsList className="w-full">
              <TabsTrigger value="login" className="flex-1">
                {isAr ? 'تسجيل الدخول' : 'Sign In'}
              </TabsTrigger>
              <TabsTrigger value="register" className="flex-1">
                {isAr ? 'حساب جديد' : 'Register'}
              </TabsTrigger>
            </TabsList>

            <TabsContent value="login" className="mt-4">
              <form onSubmit={handleLogin} className="space-y-3">
                <div className="space-y-1.5">
                  <Label htmlFor="loginEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                  <Input
                    id="loginEmail"
                    type="email"
                    dir="ltr"
                    value={loginEmail}
                    onChange={e => setLoginEmail(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="loginPassword">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                  <Input
                    id="loginPassword"
                    type="password"
                    dir="ltr"
                    value={loginPassword}
                    onChange={e => setLoginPassword(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="login2fa">
                    {isAr ? 'رمز التحقق الثنائي (إن وجد)' : '2FA Code (optional)'}
                  </Label>
                  <Input
                    id="login2fa"
                    dir="ltr"
                    inputMode="numeric"
                    value={twoFactorCode}
                    onChange={e => setTwoFactorCode(e.target.value)}
                  />
                </div>
                <Button type="submit" effect="specular" className="w-full" disabled={submitting}>
                  {submitting
                    ? isAr
                      ? 'جارٍ الدخول...'
                      : 'Signing in...'
                    : isAr
                      ? 'دخول'
                      : 'Sign In'}
                </Button>
              </form>
            </TabsContent>

            <TabsContent value="register" className="mt-4">
              <form onSubmit={handleRegister} className="space-y-3">
                <div className="space-y-1.5">
                  <Label htmlFor="regName">{isAr ? 'الاسم الكامل' : 'Display Name'}</Label>
                  <Input
                    id="regName"
                    value={regName}
                    onChange={e => setRegName(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="regEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                  <Input
                    id="regEmail"
                    type="email"
                    dir="ltr"
                    value={regEmail}
                    onChange={e => setRegEmail(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="regPassword">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                  <Input
                    id="regPassword"
                    type="password"
                    dir="ltr"
                    value={regPassword}
                    onChange={e => setRegPassword(e.target.value)}
                    required
                  />
                </div>
                <Button type="submit" effect="specular" className="w-full" disabled={submitting}>
                  {submitting
                    ? isAr
                      ? 'جارٍ الإنشاء...'
                      : 'Creating...'
                    : isAr
                      ? 'إنشاء حساب عميل'
                      : 'Create Customer Account'}
                </Button>
              </form>
            </TabsContent>
          </Tabs>
        </CardContent>
      </Card>
    </main>
  );
}
