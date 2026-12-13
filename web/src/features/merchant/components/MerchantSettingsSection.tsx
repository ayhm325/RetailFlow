import { useEffect, useState, type FormEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Circle,
  MapPin,
  Palette,
  RotateCcw,
  Settings,
  Store,
  Truck,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  type MerchantDeliveryZoneDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Textarea } from '@/components/ui/textarea';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { isAbortError, toApiError } from './merchant-labels';

interface MerchantSettingsSectionProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onRefreshStore?: () => void;
  onNavigate: (to: string) => void;
}

const HEX_COLOR_RE = /^#[0-9a-fA-F]{6}$/;

export function MerchantSettingsSection({
  slug,
  store,
  onRefreshStore,
  onNavigate,
}: MerchantSettingsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [publishedCount, setPublishedCount] = useState<number | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  // Branding state
  const [name, setName] = useState(store?.storeName ?? '');
  const [logoUrl, setLogoUrl] = useState(store?.logoUrl ?? '');
  const [logoFailed, setLogoFailed] = useState(false);
  const [primaryColor, setPrimaryColor] = useState(store?.primaryColor ?? '');
  const [contactEmail, setContactEmail] = useState(store?.contactEmail ?? '');
  const [contactPhone, setContactPhone] = useState(store?.contactPhone ?? '');
  const [brandingValidation, setBrandingValidation] = useState<string | null>(null);
  const [savingBranding, setSavingBranding] = useState(false);

  // Addresses state
  const [publicAddress, setPublicAddress] = useState(store?.publicAddress ?? '');
  const [fulfillmentAddress, setFulfillmentAddress] = useState('');
  const [savingAddresses, setSavingAddresses] = useState(false);

  // Fulfillment state
  const [deliveryEnabled, setDeliveryEnabled] = useState<'true' | 'false'>(
    store?.deliveryEnabled ? 'true' : 'false'
  );
  const [pickupEnabled, setPickupEnabled] = useState<'true' | 'false'>(
    store?.pickupEnabled ? 'true' : 'false'
  );
  const [savingFulfillment, setSavingFulfillment] = useState(false);

  // Badge policy state
  const [newProductBadgeDays, setNewProductBadgeDays] = useState(
    String(store?.newProductBadgeDays ?? 14)
  );
  const [minDiscountBadgePercent, setMinDiscountBadgePercent] = useState(
    String(store?.minDiscountBadgePercent ?? 5)
  );
  const [savingBadgePolicy, setSavingBadgePolicy] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      merchantApi.getDeliveryZones(slug, controller.signal),
      merchantApi.getProducts(slug, ProductStatus.Published, 1, 1, controller.signal),
    ])
      .then(([zoneRes, prodRes]) => {
        if (controller.signal.aborted) return;
        setZones(zoneRes);
        setPublishedCount(prodRes.totalCount);
      })
      .catch(err => {
        if (!isAbortError(err) && !controller.signal.aborted) {
          setError(toApiError(err, 'Failed to load store readiness data.'));
        }
      });
    return () => controller.abort();
  }, [slug]);

  const enabledZonesCount = zones.filter(z => z.isEnabled).length;
  const isDeliveryOn = deliveryEnabled === 'true';
  const isPickupOn = pickupEnabled === 'true';

  const brandingDirty =
    name !== (store?.storeName ?? '') ||
    logoUrl !== (store?.logoUrl ?? '') ||
    primaryColor !== (store?.primaryColor ?? '') ||
    contactEmail !== (store?.contactEmail ?? '') ||
    contactPhone !== (store?.contactPhone ?? '');

  const addressesDirty =
    publicAddress !== (store?.publicAddress ?? '') || fulfillmentAddress.trim().length > 0;

  const fulfillmentDirty =
    isDeliveryOn !== Boolean(store?.deliveryEnabled) ||
    isPickupOn !== Boolean(store?.pickupEnabled);

  const parsedNewDays = Number.parseInt(newProductBadgeDays, 10);
  const parsedMinDiscount = Number.parseInt(minDiscountBadgePercent, 10);
  const badgePolicyValid =
    Number.isInteger(parsedNewDays) &&
    parsedNewDays >= 0 &&
    parsedNewDays <= 90 &&
    Number.isInteger(parsedMinDiscount) &&
    parsedMinDiscount >= 0 &&
    parsedMinDiscount <= 90;
  const badgePolicyDirty =
    parsedNewDays !== (store?.newProductBadgeDays ?? 14) ||
    parsedMinDiscount !== (store?.minDiscountBadgePercent ?? 5);

  const resetBranding = () => {
    setName(store?.storeName ?? '');
    setLogoUrl(store?.logoUrl ?? '');
    setLogoFailed(false);
    setPrimaryColor(store?.primaryColor ?? '');
    setContactEmail(store?.contactEmail ?? '');
    setContactPhone(store?.contactPhone ?? '');
    setBrandingValidation(null);
  };

  const resetAddresses = () => {
    setPublicAddress(store?.publicAddress ?? '');
    setFulfillmentAddress('');
  };

  const resetFulfillment = () => {
    setDeliveryEnabled(store?.deliveryEnabled ? 'true' : 'false');
    setPickupEnabled(store?.pickupEnabled ? 'true' : 'false');
  };

  const checklistItems = [
    {
      id: 'branding',
      status: name.trim() ? ('completed' as const) : ('incomplete' as const),
      label: isAr ? 'هوية المتجر الأساسية (الاسم)' : 'Core brand identity (store name)',
      detail: name.trim()
        ? isAr
          ? 'مكتمل'
          : 'Configured'
        : isAr
          ? 'أدخل اسم المتجر'
          : 'Enter a store name',
      actionLabel: isAr ? 'تعديل الهوية' : 'Edit Branding',
      onAction: () => document.getElementById('settingsBrandName')?.focus(),
    },
    {
      id: 'address',
      status: publicAddress.trim() ? ('completed' as const) : ('incomplete' as const),
      label: isAr ? 'العنوان العام الظاهر للعملاء' : 'Public store address for customers',
      detail: publicAddress.trim()
        ? isAr
          ? 'مكتمل'
          : 'Configured'
        : isAr
          ? 'أضف العنوان العام للمتجر'
          : 'Add a public store address',
      actionLabel: isAr ? 'تعديل العنوان' : 'Edit Address',
      onAction: () => document.getElementById('settingsPublicAddress')?.focus(),
    },
    {
      id: 'fulfillment',
      status: isDeliveryOn || isPickupOn ? ('completed' as const) : ('attention' as const),
      label: isAr ? 'خيارات التوصيل والاستلام' : 'Delivery & pickup configuration',
      detail:
        isDeliveryOn || isPickupOn
          ? isAr
            ? 'مفعّل'
            : 'Enabled'
          : isAr
            ? 'فعّل التوصيل أو الاستلام على الأقل'
            : 'Enable at least Delivery or Pickup',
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
        ? isAr
          ? 'غير مطلوب (التوصيل معطّل)'
          : 'Not required (Delivery disabled)'
        : enabledZonesCount > 0
          ? `${formatNumber(enabledZonesCount, locale)} ${isAr ? 'مناطق نشطة' : 'active zones'}`
          : isAr
            ? 'مطلوب منطقة توصيل مفعّلة واحدة على الأقل'
            : 'At least 1 active delivery zone is required for Delivery',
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
                : isAr
                  ? 'انشر منتجاً واحداً على الأقل ليظهر للعملاء'
                  : 'Publish at least 1 product for shoppers',
            actionLabel: isAr ? 'إدارة المنتجات' : 'Manage Products',
            onAction: () => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products`),
          },
        ]
      : []),
  ];

  const handleSaveBranding = async (e: FormEvent) => {
    e.preventDefault();
    setBrandingValidation(null);
    if (!name.trim()) {
      setBrandingValidation(isAr ? 'اسم المتجر مطلوب.' : 'Store name is required.');
      return;
    }
    const trimmedColor = primaryColor.trim();
    if (trimmedColor && !HEX_COLOR_RE.test(trimmedColor)) {
      setBrandingValidation(
        isAr
          ? 'صيغة اللون الأساسي يجب أن تكون #RRGGBB (مثل #5B213A).'
          : 'Primary color must be a 6-digit hex code like #5B213A.'
      );
      return;
    }
    const trimmedLogo = logoUrl.trim();
    if (trimmedLogo && !/^(\/|https?:\/\/)/i.test(trimmedLogo)) {
      setBrandingValidation(
        isAr
          ? 'رابط الشعار يجب أن يبدأ بـ / أو http(s)://.'
          : 'Logo URL must start with / or http(s)://.'
      );
      return;
    }

    setSavingBranding(true);
    setError(null);
    setFeedback(null);
    try {
      await merchantApi.updateBranding(slug, {
        name: name.trim(),
        logoUrl: trimmedLogo || null,
        primaryColor: trimmedColor || null,
        contactEmail: contactEmail.trim() || null,
        contactPhone: contactPhone.trim() || null,
      });
      setFeedback(isAr ? 'تم حفظ الهوية التجارية للمتجر.' : 'Store branding saved.');
      onRefreshStore?.();
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ الهوية.' : 'Failed to save branding.'));
    } finally {
      setSavingBranding(false);
    }
  };

  const handleSaveAddresses = async (e: FormEvent) => {
    e.preventDefault();
    setSavingAddresses(true);
    setError(null);
    setFeedback(null);
    try {
      await merchantApi.updateAddresses(slug, {
        publicAddress: publicAddress.trim() || null,
        fulfillmentAddress: fulfillmentAddress.trim() || null,
      });
      setFeedback(isAr ? 'تم حفظ عناوين المتجر.' : 'Store addresses saved.');
      onRefreshStore?.();
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ العناوين.' : 'Failed to save addresses.'));
    } finally {
      setSavingAddresses(false);
    }
  };

  const handleSaveFulfillment = async (e: FormEvent) => {
    e.preventDefault();
    setSavingFulfillment(true);
    setError(null);
    setFeedback(null);
    try {
      await merchantApi.updateFulfillmentOptions(slug, {
        deliveryEnabled: isDeliveryOn,
        pickupEnabled: isPickupOn,
      });
      setFeedback(isAr ? 'تم حفظ خيارات التوصيل والاستلام.' : 'Fulfillment options saved.');
      onRefreshStore?.();
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ خيارات التنفيذ.' : 'Failed to save fulfillment options.'));
    } finally {
      setSavingFulfillment(false);
    }
  };

  const handleSaveBadgePolicy = async (e: FormEvent) => {
    e.preventDefault();
    if (!badgePolicyValid) return;
    setSavingBadgePolicy(true);
    setError(null);
    setFeedback(null);
    try {
      await merchantApi.updateBadgePolicy(slug, {
        newProductBadgeDays: parsedNewDays,
        minDiscountBadgePercent: parsedMinDiscount,
      });
      setFeedback(isAr ? 'تم حفظ سياسة شارات المنتجات.' : 'Product badge policy saved.');
      onRefreshStore?.();
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ سياسة الشارات.' : 'Failed to save badge policy.'));
    } finally {
      setSavingBadgePolicy(false);
    }
  };

  return (
    <section className="space-y-6" aria-labelledby="merchant-settings-heading">
      <div>
        <h2 id="merchant-settings-heading" className="flex items-center gap-2 text-lg font-bold">
          <Settings className="size-5 text-primary" aria-hidden="true" />
          <span>{isAr ? 'إعدادات المتجر والتجهيز' : 'Store Setup & Settings'}</span>
        </h2>
        <p className="text-sm text-muted-foreground">
          {isAr
            ? 'أكمل الهوية التجارية والعناوين وخيارات التوصيل والاستلام.'
            : 'Configure brand identity, store addresses, and delivery/pickup availability.'}
        </p>
      </div>

      <ApiErrorBanner error={error} />
      {feedback && (
        <div
          role="status"
          className="flex items-center gap-2 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-2.5 text-sm font-semibold text-ok-ink"
        >
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <span>{feedback}</span>
        </div>
      )}

      {isDeliveryOn && enabledZonesCount === 0 && (
        <div
          role="status"
          className="flex flex-wrap items-center justify-between gap-3 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-4 py-3 text-sm text-warn-ink"
        >
          <div className="flex items-center gap-2">
            <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
            <span>
              {isAr
                ? 'التوصيل مفعّل ولكن لا توجد أي منطقة توصيل نشطة؛ لن يتمكن العملاء من إتمام طلبات التوصيل.'
                : 'Delivery is enabled, but 0 delivery zones are active. Customers cannot complete delivery checkout until a zone is enabled.'}
            </span>
          </div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/zones`)}
          >
            {isAr ? 'إدارة مناطق التوصيل' : 'Manage Delivery Zones'}
          </Button>
        </div>
      )}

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
        </CardHeader>
        <CardContent className="space-y-2.5">
          {checklistItems.map(item => (
            <div
              key={item.id}
              className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-border/60 p-2.5 text-sm"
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
              <Button size="sm" variant="outline" onClick={item.onAction}>
                {item.actionLabel}
              </Button>
            </div>
          ))}
        </CardContent>
      </Card>

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <div className="flex items-center justify-between gap-2">
              <CardTitle className="flex items-center gap-2 text-base">
                <Palette className="size-4 text-primary" aria-hidden="true" />
                <span>{isAr ? 'الهوية التجارية' : 'Brand Identity'}</span>
              </CardTitle>
              {brandingDirty && (
                <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
              )}
            </div>
          </CardHeader>
          <CardContent>
            <form onSubmit={handleSaveBranding} className="space-y-3">
              {brandingValidation && (
                <p role="alert" className="text-xs font-medium text-destructive">
                  {brandingValidation}
                </p>
              )}
              <div className="flex items-center gap-3">
                <div className="flex size-12 shrink-0 items-center justify-center overflow-hidden rounded-[var(--radius-control)] border border-border bg-muted/40">
                  {logoUrl.trim() && !logoFailed ? (
                    <img
                      src={logoUrl.trim()}
                      alt={name.trim() || slug}
                      onError={() => setLogoFailed(true)}
                      className="h-full w-full object-cover"
                    />
                  ) : (
                    <Store className="size-5 text-muted-foreground" aria-hidden="true" />
                  )}
                </div>
                <div className="min-w-0 flex-1 space-y-1">
                  <Label htmlFor="settingsLogoUrl">{isAr ? 'رابط الشعار (URL)' : 'Logo URL'}</Label>
                  <Input
                    id="settingsLogoUrl"
                    dir="ltr"
                    value={logoUrl}
                    onChange={e => {
                      setLogoUrl(e.target.value);
                      setLogoFailed(false);
                    }}
                    placeholder="/images/logo.png"
                  />
                </div>
              </div>
              {logoFailed && logoUrl.trim() && (
                <p className="text-xs text-destructive">
                  {isAr ? 'تعذر تحميل معاينة الشعار من هذا الرابط.' : 'Could not load logo preview from this URL.'}
                </p>
              )}

              <div className="space-y-1.5">
                <Label htmlFor="settingsBrandName">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
                <Input
                  id="settingsBrandName"
                  value={name}
                  onChange={e => setName(e.target.value)}
                  required
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="settingsPrimaryColor">{isAr ? 'اللون الأساسي (#Hex)' : 'Primary Color (#Hex)'}</Label>
                <div className="flex items-center gap-2">
                  <input
                    type="color"
                    aria-label={isAr ? 'اختيار اللون الأساسي' : 'Pick primary color'}
                    value={HEX_COLOR_RE.test(primaryColor.trim()) ? primaryColor.trim() : '#5B213A'}
                    onChange={e => setPrimaryColor(e.target.value)}
                    className="h-9 w-11 cursor-pointer rounded border border-input bg-card p-1"
                  />
                  <Input
                    id="settingsPrimaryColor"
                    dir="ltr"
                    value={primaryColor}
                    onChange={e => setPrimaryColor(e.target.value)}
                    placeholder="#5B213A"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="settingsContactEmail">{isAr ? 'بريد التواصل' : 'Contact Email'}</Label>
                  <Input
                    id="settingsContactEmail"
                    type="email"
                    dir="ltr"
                    value={contactEmail}
                    onChange={e => setContactEmail(e.target.value)}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="settingsContactPhone">{isAr ? 'هاتف التواصل' : 'Contact Phone'}</Label>
                  <Input
                    id="settingsContactPhone"
                    dir="ltr"
                    value={contactPhone}
                    onChange={e => setContactPhone(e.target.value)}
                  />
                </div>
              </div>
              <div className="flex flex-wrap gap-2">
                <Button type="submit" disabled={savingBranding || !name.trim()}>
                  {savingBranding
                    ? isAr
                      ? 'جارٍ الحفظ...'
                      : 'Saving...'
                    : isAr
                      ? 'حفظ الهوية'
                      : 'Save Branding'}
                </Button>
                {brandingDirty && (
                  <Button type="button" variant="outline" onClick={resetBranding}>
                    <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
                    {isAr ? 'تراجع' : 'Reset'}
                  </Button>
                )}
              </div>
            </form>
          </CardContent>
        </Card>

        <div className="space-y-6">
          <Card>
            <CardHeader>
              <div className="flex items-center justify-between gap-2">
                <CardTitle className="flex items-center gap-2 text-base">
                  <MapPin className="size-4 text-primary" aria-hidden="true" />
                  <span>{isAr ? 'العناوين' : 'Addresses'}</span>
                </CardTitle>
                {addressesDirty && (
                  <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
                )}
              </div>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSaveAddresses} className="space-y-3">
                <div className="space-y-1.5">
                  <Label htmlFor="settingsPublicAddress">
                    {isAr ? 'العنوان العام (يظهر للعملاء)' : 'Public Address (customer-facing)'}
                  </Label>
                  <Textarea
                    id="settingsPublicAddress"
                    value={publicAddress}
                    onChange={e => setPublicAddress(e.target.value)}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="settingsFulfillmentAddress">
                    {isAr ? 'عنوان التجهيز / المستودع (داخلي — للكتابة فقط)' : 'Fulfillment / Dispatch Address (internal — write-only)'}
                  </Label>
                  <Textarea
                    id="settingsFulfillmentAddress"
                    value={fulfillmentAddress}
                    onChange={e => setFulfillmentAddress(e.target.value)}
                    placeholder={
                      isAr
                        ? 'لا يُعرض العنوان الداخلي المحفوظ في الواجهة العامة لحماية الخصوصية'
                        : 'Stored internal address is hidden from public identity DTOs'
                    }
                  />
                </div>
                <div className="flex flex-wrap gap-2">
                  <Button type="submit" disabled={savingAddresses}>
                    {savingAddresses
                      ? isAr
                        ? 'جارٍ الحفظ...'
                        : 'Saving...'
                      : isAr
                        ? 'حفظ العناوين'
                        : 'Save Addresses'}
                  </Button>
                  {addressesDirty && (
                    <Button type="button" variant="outline" onClick={resetAddresses}>
                      <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
                      {isAr ? 'تراجع' : 'Reset'}
                    </Button>
                  )}
                </div>
              </form>
            </CardContent>
          </Card>

          <Card id="settingsFulfillmentCard">
            <CardHeader>
              <div className="flex items-center justify-between gap-2">
                <CardTitle className="flex items-center gap-2 text-base">
                  <Truck className="size-4 text-primary" aria-hidden="true" />
                  <span>{isAr ? 'خيارات التوصيل والاستلام' : 'Fulfillment Options'}</span>
                </CardTitle>
                {fulfillmentDirty && (
                  <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
                )}
              </div>
              <CardDescription>
                {isAr
                  ? 'تعطيل التوصيل يمنع الطلبات عبر المناطق، وتعطيل الاستلام يخفي خيار الاستلام من الفرع.'
                  : 'Disabling Delivery stops zone-based orders; disabling Pickup removes store-pickup checkout.'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSaveFulfillment} className="space-y-3">
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <div className="space-y-1.5">
                    <Label>{isAr ? 'التوصيل' : 'Delivery'}</Label>
                    <Select
                      value={deliveryEnabled}
                      onValueChange={v => setDeliveryEnabled(v as 'true' | 'false')}
                    >
                      <SelectTrigger aria-label={isAr ? 'حالة التوصيل' : 'Delivery status'}>
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="true">{isAr ? 'مفعّل' : 'Enabled'}</SelectItem>
                        <SelectItem value="false">{isAr ? 'معطّل' : 'Disabled'}</SelectItem>
                      </SelectContent>
                    </Select>
                  </div>
                  <div className="space-y-1.5">
                    <Label>{isAr ? 'الاستلام من المتجر' : 'Store Pickup'}</Label>
                    <Select
                      value={pickupEnabled}
                      onValueChange={v => setPickupEnabled(v as 'true' | 'false')}
                    >
                      <SelectTrigger aria-label={isAr ? 'حالة الاستلام' : 'Pickup status'}>
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="true">{isAr ? 'مفعّل' : 'Enabled'}</SelectItem>
                        <SelectItem value="false">{isAr ? 'معطّل' : 'Disabled'}</SelectItem>
                      </SelectContent>
                    </Select>
                  </div>
                </div>
                <div className="flex flex-wrap gap-2">
                  <Button type="submit" disabled={savingFulfillment}>
                    {savingFulfillment
                      ? isAr
                        ? 'جارٍ الحفظ...'
                        : 'Saving...'
                      : isAr
                        ? 'حفظ خيارات التنفيذ'
                        : 'Save Fulfillment Options'}
                  </Button>
                  {fulfillmentDirty && (
                    <Button type="button" variant="outline" onClick={resetFulfillment}>
                      <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
                      {isAr ? 'تراجع' : 'Reset'}
                    </Button>
                  )}
                </div>
              </form>
            </CardContent>
          </Card>

          <Card id="settingsBadgePolicyCard">
            <CardHeader>
              <div className="flex items-center justify-between gap-2">
                <CardTitle className="flex items-center gap-2 text-base">
                  <span>{isAr ? 'سياسة شارات المنتجات' : 'Product Badge Policy'}</span>
                </CardTitle>
                {badgePolicyDirty && (
                  <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
                )}
              </div>
              <CardDescription>
                {isAr
                  ? 'حدد مدة ظهور شارة "جديد" من تاريخ النشر (0 لتعطيلها) والحد الأدنى لنسبة الخصم لإظهار شارة التخفيض.'
                  : 'Control how many days products show as "New" (0 disables) and the minimum discount percentage to display a sale badge.'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSaveBadgePolicy} className="space-y-3">
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <div className="space-y-1.5">
                    <Label htmlFor="newProductBadgeDaysInput">
                      {isAr ? 'مدة شارة جديد (بالأيام، 0–90)' : 'New badge window (days, 0–90)'}
                    </Label>
                    <Input
                      id="newProductBadgeDaysInput"
                      type="number"
                      min={0}
                      max={90}
                      value={newProductBadgeDays}
                      onChange={e => setNewProductBadgeDays(e.target.value)}
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="minDiscountBadgePercentInput">
                      {isAr ? 'الحد الأدنى لشارة الخصم (%， 0–90)' : 'Minimum discount badge (%, 0–90)'}
                    </Label>
                    <Input
                      id="minDiscountBadgePercentInput"
                      type="number"
                      min={0}
                      max={90}
                      value={minDiscountBadgePercent}
                      onChange={e => setMinDiscountBadgePercent(e.target.value)}
                    />
                  </div>
                </div>
                <div className="flex flex-wrap gap-2">
                  <Button type="submit" disabled={savingBadgePolicy || !badgePolicyValid}>
                    {savingBadgePolicy
                      ? isAr
                        ? 'جارٍ الحفظ...'
                        : 'Saving...'
                      : isAr
                        ? 'حفظ سياسة الشارات'
                        : 'Save Badge Policy'}
                  </Button>
                </div>
              </form>
            </CardContent>
          </Card>
        </div>
      </div>
    </section>
  );
}
