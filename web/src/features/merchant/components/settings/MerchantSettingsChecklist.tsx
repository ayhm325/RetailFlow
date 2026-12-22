import { AlertTriangle, CheckCircle2, Circle } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatNumber } from '@/lib/format';
import { getMotionSafeScrollBehavior } from '@/lib/motion';

export function MerchantSettingsChecklist({
  slug,
  isAr,
  locale,
  storeName,
  publicAddress,
  isDeliveryOn,
  isPickupOn,
  enabledZonesCount,
  publishedCount,
  currencyCode,
  timeZoneId,
  onNavigate,
}: {
  slug: string;
  isAr: boolean;
  locale: string;
  storeName: string;
  publicAddress: string;
  isDeliveryOn: boolean;
  isPickupOn: boolean;
  enabledZonesCount: number;
  publishedCount: number | null;
  currencyCode?: string | null;
  timeZoneId?: string | null;
  onNavigate: (to: string) => void;
}) {
  const checklistItems = [
    {
      id: 'branding',
      status: storeName.trim() ? ('completed' as const) : ('incomplete' as const),
      label: isAr ? 'هوية المتجر الأساسية (الاسم)' : 'Core brand identity (store name)',
      detail: storeName.trim()
        ? isAr ? 'مكتمل' : 'Configured'
        : isAr ? 'أدخل اسم المتجر' : 'Enter a store name',
      actionLabel: isAr ? 'تعديل الهوية' : 'Edit Branding',
      onAction: () => document.getElementById('settingsBrandName')?.focus(),
    },
    {
      id: 'address',
      status: publicAddress.trim() ? ('completed' as const) : ('incomplete' as const),
      label: isAr ? 'العنوان العام الظاهر للعملاء' : 'Public store address for customers',
      detail: publicAddress.trim()
        ? isAr ? 'مكتمل' : 'Configured'
        : isAr ? 'أضف العنوان العام للمتجر' : 'Add a public store address',
      actionLabel: isAr ? 'تعديل العنوان' : 'Edit Address',
      onAction: () => document.getElementById('settingsPublicAddress')?.focus(),
    },
    {
      id: 'fulfillment',
      status: isDeliveryOn || isPickupOn ? ('completed' as const) : ('attention' as const),
      label: isAr ? 'خيارات التوصيل والاستلام' : 'Delivery & pickup configuration',
      detail:
        isDeliveryOn || isPickupOn
          ? isAr ? 'مفعّل' : 'Enabled'
          : isAr ? 'فعّل التوصيل أو الاستلام على الأقل' : 'Enable at least Delivery or Pickup',
      actionLabel: isAr ? 'تعديل الخيارات' : 'Configure',
      onAction: () => document.getElementById('settingsFulfillmentCard')?.scrollIntoView({ behavior: getMotionSafeScrollBehavior() }),
    },
    {
      id: 'zones',
      status: !isDeliveryOn
        ? ('completed' as const)
        : enabledZonesCount > 0
          ? ('completed' as const)
          : ('attention' as const),
      label: isAr ? 'مناطق التوصيل المفعّلة' : 'Active delivery zones',
      detail: !isDeliveryOn
        ? isAr ? 'غير مطلوب (التوصيل معطّل)' : 'Not required (Delivery disabled)'
        : enabledZonesCount > 0
          ? `${formatNumber(enabledZonesCount, locale)} ${isAr ? 'مناطق نشطة' : 'active zones'}`
          : isAr ? 'مطلوب منطقة توصيل مفعّلة واحدة على الأقل' : 'At least 1 active delivery zone is required for Delivery',
      actionLabel: isAr ? 'إدارة المناطق' : 'Manage Zones',
      onAction: () => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/zones`),
    },
    ...(publishedCount !== null
      ? [
          {
            id: 'products',
            status: publishedCount > 0 ? ('completed' as const) : ('incomplete' as const),
            label: isAr ? 'المنتجات المنشورة في الكتالوج' : 'Published catalog products',
            detail:
              publishedCount > 0
                ? `${formatNumber(publishedCount, locale)} ${isAr ? 'منتجات منشورة' : 'published'}`
                : isAr ? 'انشر منتجاً واحداً على الأقل ليظهر للعملاء' : 'Publish at least 1 product for shoppers',
            actionLabel: isAr ? 'إدارة المنتجات' : 'Manage Products',
            onAction: () => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products`),
          },
        ]
      : []),
  ];

  const completedChecklistCount = checklistItems.filter(item => item.status === 'completed').length;

  return (
    <aside className="space-y-4 lg:sticky lg:top-24 lg:order-2">
      <Card>
        <CardHeader>
          <CardTitle className="text-base">
            {isAr ? 'قائمة جاهزية المتجر' : 'Store Setup Checklist'}
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'تعكس هذه القائمة الحالة الفعلية لبيانات المتجر المقروءة من الخادم.'
              : 'Derived from actual store, delivery-zone, and catalog state.'}
          </CardDescription>
          <div className="space-y-1.5 pt-2">
            <div className="flex items-center justify-between text-xs">
              <span className="text-muted-foreground">{isAr ? 'التقدم' : 'Progress'}</span>
              <span className="font-semibold tabular-nums text-foreground">
                {formatNumber(completedChecklistCount, locale)} / {formatNumber(checklistItems.length, locale)}
              </span>
            </div>
            <div className="h-1.5 overflow-hidden rounded-full bg-muted/60" aria-hidden="true">
              <div
                className="h-full rounded-full bg-primary transition-[width] duration-500"
                style={{ width: `${checklistItems.length ? (completedChecklistCount / checklistItems.length) * 100 : 0}%` }}
              />
            </div>
          </div>
        </CardHeader>
        <CardContent className="space-y-2">
          {checklistItems.map(item => (
            <div
              key={item.id}
              className="space-y-2 rounded-[var(--radius-control)] border border-border/60 p-2.5 text-sm"
            >
              <div className="flex items-start gap-2">
                {item.status === 'completed' ? (
                  <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-ok-ink" aria-hidden="true" />
                ) : item.status === 'attention' ? (
                  <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warn-ink" aria-hidden="true" />
                ) : (
                  <Circle className="mt-0.5 size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
                )}
                <div>
                  <p className="font-medium text-foreground">{item.label}</p>
                  <p className="text-xs text-muted-foreground">{item.detail}</p>
                </div>
              </div>
              <Button
                size="sm"
                variant={item.status === 'completed' ? 'ghost' : 'outline'}
                className="w-full"
                onClick={item.onAction}
              >
                {item.actionLabel}
              </Button>
            </div>
          ))}
        </CardContent>
      </Card>

      {(currencyCode || timeZoneId) && (
        <dl className="grid grid-cols-2 gap-3 rounded-[var(--radius-card)] border border-border/70 bg-well/40 p-4 text-xs">
          <div className="space-y-1">
            <dt className="text-muted-foreground">{isAr ? 'العملة:' : 'Currency:'}</dt>
            <dd className="font-mono text-sm font-semibold text-foreground">{currencyCode}</dd>
          </div>
          {timeZoneId && (
            <div className="space-y-1">
              <dt className="text-muted-foreground">{isAr ? 'المنطقة الزمنية:' : 'Time Zone:'}</dt>
              <dd className="truncate font-mono text-sm font-semibold text-foreground">{timeZoneId}</dd>
            </div>
          )}
        </dl>
      )}
    </aside>
  );
}
