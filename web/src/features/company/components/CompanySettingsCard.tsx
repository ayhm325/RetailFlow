import { useState, type FormEvent } from 'react';
import { Building2, CheckCircle2, Save } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { companyApi } from '../api/company-api';

export interface CompanySettingsCardProps {
  isAr: boolean;
  merchantAccountId: string;
  initialName: string;
  onRenamed: (newName: string) => void;
}

export function CompanySettingsCard({
  isAr,
  merchantAccountId,
  initialName,
  onRenamed,
}: CompanySettingsCardProps) {
  const [name, setName] = useState(initialName);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    const trimmed = name.trim();
    if (!trimmed) {
      setError(isAr ? 'اسم الشركة مطلوب.' : 'Company name is required.');
      return;
    }

    setSaving(true);
    try {
      const updated = await companyApi.renameCompany(merchantAccountId, trimmed);
      setName(updated.name);
      onRenamed(updated.name);
      setSuccess(
        isAr
          ? `تم تحديث اسم الشركة إلى "${updated.name}".`
          : `Company renamed to "${updated.name}".`
      );
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSaving(false);
    }
  };

  return (
    <Card className="border-border/70 shadow-[var(--shadow-card)]">
      <CardHeader>
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-[var(--radius-control)] bg-primary/10 text-primary">
            <Building2 className="size-4.5" aria-hidden="true" />
          </span>
          <div>
            <CardTitle className="text-base">
              {isAr ? 'إعدادات اسم الشركة' : 'Company Name Settings'}
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'استبدل الاسم الافتراضي للشركة بالاسم التجاري الرسمي.'
                : 'Replace the system-generated default name with your official company name.'}
            </CardDescription>
          </div>
        </div>
      </CardHeader>
      <CardContent>
        <form onSubmit={handleSubmit} className="space-y-4">
          {error ? <ApiErrorBanner error={error} /> : null}
          {success ? (
            <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
              <CheckCircle2 className="size-4" aria-hidden="true" />
              <AlertDescription>{success}</AlertDescription>
            </Alert>
          ) : null}

          <div className="space-y-1.5">
            <Label htmlFor="company-name-input">
              {isAr ? 'اسم الشركة' : 'Company Name'}
            </Label>
            <Input
              id="company-name-input"
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder={isAr ? 'مثال: شركة ABC للتجارة' : 'e.g. ABC Trading Co.'}
              maxLength={200}
              disabled={saving}
              required
            />
          </div>

          <Button type="submit" disabled={saving} className="gap-2">
            <Save className="size-4" aria-hidden="true" />
            {saving
              ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
              : isAr ? 'حفظ اسم الشركة' : 'Save Company Name'}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
