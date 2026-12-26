import { Copy, ExternalLink } from 'lucide-react';
import { StoreType, type PlatformStoreDetailsDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime, formatNumber } from '@/lib/format';
import { getPlatformStoreStatusLabel } from '../view-models/platform-admin.view-model';

interface PlatformAdminStoreDetailsCardProps {
  isAr: boolean;
  locale: string;
  detailsLoading: boolean;
  storeDetails: PlatformStoreDetailsDto | null;
  copiedId: boolean;
  canApprove: boolean;
  canSuspend: boolean;
  canReject: boolean;
  lifecycleBusy: boolean;
  editStoreType: StoreType | null;
  updatingStoreType: boolean;
  onCopyStoreId: (id: string) => void;
  onLifecycleAction: (action: 'approve' | 'reactivate' | 'suspend' | 'reject') => void;
  onEditStoreTypeChange: (nextType: StoreType) => void;
  onSaveStoreType: () => void;
}

export function PlatformAdminStoreDetailsCard({
  isAr,
  locale,
  detailsLoading,
  storeDetails,
  copiedId,
  canApprove,
  canSuspend,
  canReject,
  lifecycleBusy,
  editStoreType,
  updatingStoreType,
  onCopyStoreId,
  onLifecycleAction,
  onEditStoreTypeChange,
  onSaveStoreType,
}: PlatformAdminStoreDetailsCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-base">
          {isAr ? 'تفاصيل المتجر ودورة الحياة' : 'Store Details & Lifecycle'}
        </CardTitle>
        <CardDescription>
          {isAr
            ? 'مراجعة الإعدادات وتنفيذ انتقالات الحالة المعتمدة من الخادم.'
            : 'Inspect configuration and run validated store lifecycle transitions.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {detailsLoading && !storeDetails ? (
          <Skeleton className="h-44 w-full" />
        ) : storeDetails ? (
          <>
            <div className="space-y-2 rounded-[var(--radius-control)] border border-border/70 bg-muted/30 p-3 text-sm">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="font-semibold">{storeDetails.name}</span>
                <Badge
                  variant={
                    storeDetails.status === 2
                      ? 'success'
                      : storeDetails.status === 4
                        ? 'destructive'
                        : 'warning'
                  }
                >
                  {getPlatformStoreStatusLabel(storeDetails.status, isAr)}
                </Badge>
              </div>
              {(storeDetails.status === 3 || storeDetails.status === 4) && storeDetails.statusReason && (
                <div
                  role="status"
                  className={
                    storeDetails.status === 4
                      ? 'flex flex-col gap-0.5 rounded-[var(--radius-control)] border border-destructive/35 bg-destructive/10 p-2.5 text-xs text-destructive'
                      : 'flex flex-col gap-0.5 rounded-[var(--radius-control)] border border-[var(--warn-ink)]/35 bg-[var(--warn-bg)] p-2.5 text-xs text-[var(--warn-ink)]'
                  }
                >
                  <p className="font-semibold">
                    {storeDetails.status === 4
                      ? isAr ? 'سبب الرفض:' : 'Rejection Reason:'
                      : storeDetails.suspensionKind === 2
                        ? isAr ? 'تعليق أمني — السبب:' : 'Security Suspension — Reason:'
                        : storeDetails.suspensionKind === 1
                          ? isAr ? 'تعليق مؤقت — السبب:' : 'Temporary Suspension — Reason:'
                          : isAr ? 'تعليق سابق (غير محدد) — السبب:' : 'Legacy Suspension (Unknown) — Reason:'}{' '}
                    <span className="font-normal">{storeDetails.statusReason}</span>
                  </p>
                  {storeDetails.statusChangedAtUtc && (
                    <p className="text-[11px] opacity-90 tabular-nums">
                      {isAr ? 'بتاريخ:' : 'Changed at:'}{' '}
                      {formatDateTime(new Date(storeDetails.statusChangedAtUtc), locale)}
                    </p>
                  )}
                </div>
              )}
              <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                <span>
                  {isAr ? 'المعرّف:' : 'ID:'} <bdi dir="ltr">{storeDetails.id}</bdi>
                </span>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  className="h-6 px-2 text-xs"
                  onClick={() => onCopyStoreId(storeDetails.id)}
                >
                  <Copy className="size-3" aria-hidden="true" />
                  <span>{copiedId ? (isAr ? 'تم النسخ' : 'Copied') : isAr ? 'نسخ' : 'Copy'}</span>
                </Button>
              </div>
              <p className="text-xs text-muted-foreground">
                {isAr ? 'الرابط:' : 'Slug:'} <bdi dir="ltr">{storeDetails.slug}</bdi> ·{' '}
                {isAr ? 'العملة:' : 'Currency:'}{' '}
                <bdi dir="ltr">{storeDetails.currencyCode}</bdi> ·{' '}
                {isAr ? 'المنطقة الزمنية:' : 'Timezone:'}{' '}
                <bdi dir="ltr">{storeDetails.timeZoneId}</bdi>
              </p>
              <p className="text-xs text-muted-foreground">
                {isAr ? 'التصنيفات:' : 'Categories:'}{' '}
                <span className="tabular-nums">{formatNumber(storeDetails.categoryCount, locale)}</span>{' '}
                · {isAr ? 'المنتجات:' : 'Products:'}{' '}
                <span className="tabular-nums">{formatNumber(storeDetails.productCount, locale)}</span>
                {' · '}
                {isAr ? 'أُنشئ:' : 'Created:'}{' '}
                <span className="tabular-nums">{formatDateTime(new Date(storeDetails.createdAtUtc), locale)}</span>
              </p>
              <div className="flex flex-wrap items-center gap-1.5 text-[11px]">
                <Badge variant={storeDetails.deliveryEnabled ? 'success' : 'secondary'}>
                  {storeDetails.deliveryEnabled
                    ? isAr ? 'التوصيل مفعّل' : 'Delivery Enabled'
                    : isAr ? 'التوصيل معطّل' : 'Delivery Disabled'}
                </Badge>
                <Badge variant={storeDetails.pickupEnabled ? 'success' : 'secondary'}>
                  {storeDetails.pickupEnabled
                    ? isAr ? 'الاستلام مفعّل' : 'Pickup Enabled'
                    : isAr ? 'الاستلام معطّل' : 'Pickup Disabled'}
                </Badge>
              </div>
              {(storeDetails.contactEmail || storeDetails.contactPhone || storeDetails.publicAddress) && (
                <div className="flex flex-col gap-0.5 text-xs text-muted-foreground">
                  {(storeDetails.contactEmail || storeDetails.contactPhone) && (
                    <div className="flex flex-wrap items-center gap-x-3 gap-y-0.5">
                      {storeDetails.contactEmail && (
                        <span>
                          {isAr ? 'البريد:' : 'Email:'}{' '}
                          <bdi dir="ltr">{storeDetails.contactEmail}</bdi>
                        </span>
                      )}
                      {storeDetails.contactPhone && (
                        <span className="tabular-nums">
                          {isAr ? 'الهاتف:' : 'Phone:'}{' '}
                          <bdi dir="ltr">{storeDetails.contactPhone}</bdi>
                        </span>
                      )}
                    </div>
                  )}
                  {storeDetails.publicAddress && (
                    <span>
                      {isAr ? 'العنوان العام:' : 'Address:'} {storeDetails.publicAddress}
                    </span>
                  )}
                </div>
              )}
              <div className="flex flex-wrap gap-2 pt-1">
                <a
                  href={`/s/${encodeURIComponent(storeDetails.slug)}`}
                  className="inline-flex items-center gap-1 text-xs font-medium text-primary underline underline-offset-4"
                >
                  <span>{isAr ? 'فتح الواجهة العامة' : 'Open Storefront'}</span>
                  <ExternalLink className="size-3" aria-hidden="true" />
                </a>
                <a
                  href={`/s/${encodeURIComponent(storeDetails.slug)}/merchant`}
                  className="inline-flex items-center gap-1 text-xs font-medium text-primary underline underline-offset-4"
                >
                  <span>{isAr ? 'بوابة التاجر' : 'Merchant Workspace'}</span>
                  <ExternalLink className="size-3" aria-hidden="true" />
                </a>
              </div>
            </div>

            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                size="sm"
                disabled={!canApprove || lifecycleBusy}
                onClick={() =>
                  onLifecycleAction(storeDetails.status === 3 ? 'reactivate' : 'approve')
                }
              >
                {storeDetails.status === 3
                  ? isAr
                    ? 'إعادة تفعيل المتجر'
                    : 'Reactivate Store'
                  : isAr
                    ? 'اعتماد المتجر'
                    : 'Approve Store'}
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={!canSuspend || lifecycleBusy}
                onClick={() => onLifecycleAction('suspend')}
              >
                {isAr ? 'تعليق المتجر' : 'Suspend Store'}
              </Button>
              <Button
                type="button"
                size="sm"
                variant="destructive"
                disabled={!canReject || lifecycleBusy}
                onClick={() => onLifecycleAction('reject')}
              >
                {isAr ? 'رفض المتجر' : 'Reject Store'}
              </Button>
            </div>

            <div className="space-y-2 border-t border-border/70 pt-3">
              <Label htmlFor="editStoreType">
                {isAr ? 'تعديل نوع المتجر' : 'Change Store Type'}
              </Label>
              <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
                <Select
                  value={String(editStoreType ?? storeDetails.storeType)}
                  onValueChange={v => onEditStoreTypeChange(Number(v) as StoreType)}
                >
                  <SelectTrigger
                    id="editStoreType"
                    className="w-full"
                    aria-label={isAr ? 'تعديل نوع المتجر' : 'Change Store Type'}
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value={String(StoreType.Physical)}>
                      {isAr ? 'متجر فعلي (Physical)' : 'Physical'}
                    </SelectItem>
                    <SelectItem value={String(StoreType.OnlineOnly)}>
                      {isAr ? 'إلكتروني فقط (OnlineOnly)' : 'OnlineOnly'}
                    </SelectItem>
                  </SelectContent>
                </Select>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  className="shrink-0 whitespace-nowrap"
                  disabled={
                    updatingStoreType ||
                    (editStoreType ?? storeDetails.storeType) === storeDetails.storeType
                  }
                  onClick={onSaveStoreType}
                >
                  {updatingStoreType
                    ? isAr
                      ? 'جارٍ الحفظ...'
                      : 'Saving...'
                    : isAr
                      ? 'حفظ النوع'
                      : 'Save Type'}
                </Button>
              </div>
            </div>
          </>
        ) : null}
      </CardContent>
    </Card>
  );
}
