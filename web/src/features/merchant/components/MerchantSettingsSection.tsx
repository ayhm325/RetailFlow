import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Circle,
  MapPin,
  Palette,
  RefreshCw,
  RotateCcw,
  Settings,
  Store,
  Truck,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  StoreType,
  type MerchantDeliveryZoneDto,
  type MerchantStoreSettingsDto,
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
import { getSafeImageUrl } from '@/lib/url-safety';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { isAbortError, isConcurrencyConflictError, toApiError } from './merchant-labels';
import { ConcurrencyConflictBanner, OperationNoticeBanner, SectionErrorState } from './MerchantFeedbackBanners';
import { MerchantPageHeader } from './shared/MerchantPageHeader';

interface MerchantSettingsSectionProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onRefreshStore?: () => void;
  onNavigate: (to: string) => void;
}

export function MerchantSettingsSection({
  slug,
  store,
  onRefreshStore,
  onNavigate,
}: MerchantSettingsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [publishedCount, setPublishedCount] = useState<number | null>(null);
  const [serverSettings, setServerSettings] = useState<MerchantStoreSettingsDto | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [settledKey, setSettledKey] = useState('');
  const [zonesLoadError, setZonesLoadError] = useState<ApiError | null>(null);
  const [productsLoadError, setProductsLoadError] = useState<ApiError | null>(null);
  const [settingsLoadError, setSettingsLoadError] = useState<ApiError | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  const queryKey = `${slug}:${reloadTick}`;
  const loading = settledKey !== queryKey;

  // Branding state
  const [name, setName] = useState(store?.storeName ?? '');
  const [logoUrl, setLogoUrl] = useState(store?.logoUrl ?? '');
  const [logoFailed, setLogoFailed] = useState(false);
  const safeLogoUrl = getSafeImageUrl(logoUrl);
  const [contactEmail, setContactEmail] = useState(store?.contactEmail ?? '');
  const [contactPhone, setContactPhone] = useState(store?.contactPhone ?? '');
  const [brandingValidation, setBrandingValidation] = useState<string | null>(null);
  const [savingBranding, setSavingBranding] = useState(false);

  // Addresses state
  const isOnlineOnly = (serverSettings?.storeType ?? store?.storeType) === StoreType.OnlineOnly;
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

  // Inventory policy state
  const [lowStockThreshold, setLowStockThreshold] = useState('5');
  const [savedLowStockThreshold, setSavedLowStockThreshold] = useState(5);
  const [savingInventoryPolicy, setSavingInventoryPolicy] = useState(false);

  const reloadSettings = useCallback(() => {
    setConflictError(null);
    setReloadTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    Promise.allSettled([
      merchantApi.getDeliveryZones(slug, controller.signal),
      merchantApi.getProducts(slug, ProductStatus.Published, 1, 1, controller.signal),
      typeof merchantApi.getSettings === 'function'
        ? merchantApi.getSettings(slug, controller.signal)
        : Promise.resolve(null),
    ])
      .then(([zoneResult, productsResult, settingsResult]) => {
        if (ignore || controller.signal.aborted) return;
        if (zoneResult.status === 'fulfilled') {
          setZones(zoneResult.value);
          setZonesLoadError(null);
        } else {
          setZonesLoadError(toApiError(zoneResult.reason, isAr ? 'تعذر تحميل مناطق التوصيل.' : 'Failed to load delivery zones.'));
        }
        if (productsResult.status === 'fulfilled') {
          setPublishedCount(productsResult.value.totalCount);
          setProductsLoadError(null);
        } else {
          setProductsLoadError(toApiError(productsResult.reason, isAr ? 'تعذر تحميل عدد المنتجات المنشورة.' : 'Failed to load published product count.'));
        }
        if (settingsResult.status === 'fulfilled' && settingsResult.value) {
          const settingsRes = settingsResult.value;
          setSettingsLoadError(null);
          setServerSettings(prev => {
            const isFirstLoad = prev === null;
            if (isFirstLoad || name === (prev.storeName ?? '')) setName(settingsRes.storeName);
            if (isFirstLoad || logoUrl === (prev.logoUrl ?? '')) setLogoUrl(settingsRes.logoUrl ?? '');
            if (isFirstLoad || contactEmail === (prev.contactEmail ?? '')) setContactEmail(settingsRes.contactEmail ?? '');
            if (isFirstLoad || contactPhone === (prev.contactPhone ?? '')) setContactPhone(settingsRes.contactPhone ?? '');
            if (isFirstLoad || publicAddress === (prev.publicAddress ?? '')) setPublicAddress(settingsRes.publicAddress ?? '');
            if (isFirstLoad || fulfillmentAddress === (prev.fulfillmentAddress ?? '')) setFulfillmentAddress(settingsRes.fulfillmentAddress ?? '');
            if (isFirstLoad || deliveryEnabled === (prev.deliveryEnabled ? 'true' : 'false')) {
              setDeliveryEnabled(settingsRes.deliveryEnabled ? 'true' : 'false');
            }
            if (isFirstLoad || pickupEnabled === (prev.pickupEnabled ? 'true' : 'false')) {
              setPickupEnabled(settingsRes.pickupEnabled ? 'true' : 'false');
            }
            if (isFirstLoad || newProductBadgeDays === String(prev.newProductBadgeDays)) {
              setNewProductBadgeDays(String(settingsRes.newProductBadgeDays));
            }
            if (isFirstLoad || minDiscountBadgePercent === String(prev.minDiscountBadgePercent)) {
              setMinDiscountBadgePercent(String(settingsRes.minDiscountBadgePercent));
            }
            if (isFirstLoad || lowStockThreshold === String(prev.lowStockThreshold)) {
              setLowStockThreshold(String(settingsRes.lowStockThreshold));
            }
            setSavedLowStockThreshold(settingsRes.lowStockThreshold);
            return settingsRes;
          });
        } else {
          setServerSettings(null);
          setSettingsLoadError(settingsResult.status === 'rejected'
            ? toApiError(settingsResult.reason, isAr ? 'تعذر تحميل إعدادات المتجر.' : 'Failed to load store settings.')
            : toApiError(new Error('Store settings unavailable.'), isAr ? 'إعدادات المتجر غير متاحة.' : 'Store settings are unavailable.'));
        }
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setSettingsLoadError(toApiError(err, isAr ? 'تعذر تحميل إعدادات المتجر.' : 'Failed to load store settings.'));
        setSettledKey(queryKey);
      });
    return () => {
      ignore = true;
      controller.abort();
    };
    // Intentionally sync on slug/queryKey only; dirty checks compare against prev serverSettings.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [slug, queryKey]);

  const enabledZonesCount = zones.filter(z => z.isEnabled).length;
  const isDeliveryOn = deliveryEnabled === 'true';
  const isPickupOn = pickupEnabled === 'true';

  const baseBranding = serverSettings ?? store;
  const brandingDirty =
    name !== (baseBranding?.storeName ?? '') ||
    logoUrl !== (baseBranding?.logoUrl ?? '') ||
    contactEmail !== (baseBranding?.contactEmail ?? '') ||
    contactPhone !== (baseBranding?.contactPhone ?? '');

  const addressesDirty =
    publicAddress !== (serverSettings?.publicAddress ?? store?.publicAddress ?? '') ||
    fulfillmentAddress !== (serverSettings?.fulfillmentAddress ?? '');

  const fulfillmentDirty =
    isDeliveryOn !== Boolean(serverSettings?.deliveryEnabled ?? store?.deliveryEnabled) ||
    isPickupOn !== Boolean(serverSettings?.pickupEnabled ?? store?.pickupEnabled);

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
    parsedNewDays !== (serverSettings?.newProductBadgeDays ?? store?.newProductBadgeDays ?? 14) ||
    parsedMinDiscount !== (serverSettings?.minDiscountBadgePercent ?? store?.minDiscountBadgePercent ?? 5);

  const parsedLowStockThreshold = Number.parseInt(lowStockThreshold, 10);
  const inventoryPolicyValid =
    Number.isInteger(parsedLowStockThreshold) &&
    parsedLowStockThreshold >= 0 &&
    parsedLowStockThreshold <= 1000;
  const inventoryPolicyDirty = parsedLowStockThreshold !== savedLowStockThreshold;

  const resetBranding = () => {
    setName(serverSettings?.storeName ?? store?.storeName ?? '');
    setLogoUrl(serverSettings?.logoUrl ?? store?.logoUrl ?? '');
    setLogoFailed(false);
    setContactEmail(serverSettings?.contactEmail ?? store?.contactEmail ?? '');
    setContactPhone(serverSettings?.contactPhone ?? store?.contactPhone ?? '');
    setBrandingValidation(null);
  };

  const resetAddresses = () => {
    setPublicAddress(serverSettings?.publicAddress ?? store?.publicAddress ?? '');
    setFulfillmentAddress(serverSettings?.fulfillmentAddress ?? '');
  };

  const resetFulfillment = () => {
    setDeliveryEnabled((serverSettings?.deliveryEnabled ?? store?.deliveryEnabled) ? 'true' : 'false');
    setPickupEnabled((serverSettings?.pickupEnabled ?? store?.pickupEnabled) ? 'true' : 'false');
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
  const completedChecklistCount = checklistItems.filter(item => item.status === 'completed').length;

  const handleSaveBranding = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.storeVersion) { setError(toApiError(new Error('Store version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.')); return; }
    setBrandingValidation(null);
    if (!name.trim()) {
      setBrandingValidation(isAr ? 'اسم المتجر مطلوب.' : 'Store name is required.');
      return;
    }
    const trimmedLogo = logoUrl.trim();
    const safeLogo = getSafeImageUrl(trimmedLogo);
    if (trimmedLogo && !safeLogo) {
      setBrandingValidation(
        isAr
          ? 'رابط الشعار يجب أن يكون HTTPS أو مساراً محلياً آمناً يبدأ بـ /.'
          : 'Logo URL must be HTTPS or a safe same-origin path starting with /.'
      );
      return;
    }

    setSavingBranding(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      const updated = await merchantApi.updateBranding(
        slug,
        {
          name: name.trim(),
          logoUrl: safeLogo,
          primaryColor: serverSettings?.primaryColor ?? store?.primaryColor ?? null,
          contactEmail: contactEmail.trim() || null,
          contactPhone: contactPhone.trim() || null,
        },
        serverSettings?.storeVersion
      );
      if (updated) {
        setServerSettings(updated);
      }
      setFeedback(isAr ? 'تم حفظ الهوية التجارية للمتجر.' : 'Store branding saved.');
      onRefreshStore?.();
    } catch (err) {
      const apiError = toApiError(err, isAr ? 'تعذر حفظ الهوية.' : 'Failed to save branding.');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSavingBranding(false);
    }
  };

  const handleSaveAddresses = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.settingsVersion) { setError(toApiError(new Error('Settings version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.')); return; }
    setSavingAddresses(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      const updated = await merchantApi.updateAddresses(
        slug,
        {
          publicAddress: isOnlineOnly ? null : (publicAddress.trim() || null),
          fulfillmentAddress: fulfillmentAddress.trim() || null,
        },
        serverSettings?.settingsVersion
      );
      if (updated) {
        setServerSettings(updated);
        setPublicAddress(updated.publicAddress ?? '');
        setFulfillmentAddress(updated.fulfillmentAddress ?? '');
      }
      setFeedback(isAr ? 'تم حفظ عناوين المتجر.' : 'Store addresses saved.');
      onRefreshStore?.();
    } catch (err) {
      const apiError = toApiError(err, isAr ? 'تعذر حفظ العناوين.' : 'Failed to save addresses.');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSavingAddresses(false);
    }
  };

  const handleSaveFulfillment = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.settingsVersion) { setError(toApiError(new Error('Settings version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.')); return; }
    setSavingFulfillment(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      const updated = await merchantApi.updateFulfillmentOptions(
        slug,
        {
          deliveryEnabled: isDeliveryOn,
          pickupEnabled: isPickupOn,
        },
        serverSettings?.settingsVersion
      );
      if (updated) {
        setServerSettings(updated);
      }
      setFeedback(isAr ? 'تم حفظ خيارات التوصيل والاستلام.' : 'Fulfillment options saved.');
      onRefreshStore?.();
    } catch (err) {
      const apiError = toApiError(err, isAr ? 'تعذر حفظ خيارات التنفيذ.' : 'Failed to save fulfillment options.');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSavingFulfillment(false);
    }
  };

  const handleSaveBadgePolicy = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.settingsVersion) { setError(toApiError(new Error('Settings version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.')); return; }
    if (!badgePolicyValid) return;
    setSavingBadgePolicy(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      const updated = await merchantApi.updateBadgePolicy(
        slug,
        {
          newProductBadgeDays: parsedNewDays,
          minDiscountBadgePercent: parsedMinDiscount,
        },
        serverSettings?.settingsVersion
      );
      if (updated) {
        setServerSettings(updated);
      }
      setFeedback(isAr ? 'تم حفظ سياسة شارات المنتجات.' : 'Product badge policy saved.');
      onRefreshStore?.();
    } catch (err) {
      const apiError = toApiError(err, isAr ? 'تعذر حفظ سياسة الشارات.' : 'Failed to save badge policy.');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSavingBadgePolicy(false);
    }
  };

  const handleSaveInventoryPolicy = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.settingsVersion) { setError(toApiError(new Error('Settings version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.')); return; }
    if (!inventoryPolicyValid) return;
    setSavingInventoryPolicy(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      const updated = await merchantApi.updateInventoryPolicy(
        slug,
        {
          lowStockThreshold: parsedLowStockThreshold,
        },
        serverSettings?.settingsVersion
      );
      if (updated) {
        setServerSettings(updated);
        setSavedLowStockThreshold(updated.lowStockThreshold);
      } else {
        setSavedLowStockThreshold(parsedLowStockThreshold);
      }
      setFeedback(isAr ? 'تم حفظ حد تنبيه المخزون المنخفض.' : 'Low-stock threshold saved.');
    } catch (err) {
      const apiError = toApiError(err, isAr ? 'تعذر حفظ حد المخزون.' : 'Failed to save inventory policy.');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSavingInventoryPolicy(false);
    }
  };

  return (
    <section className="space-y-6" aria-label={isAr ? 'إعدادات المتجر والتجهيز' : 'Store Setup & Settings'}>
      <MerchantPageHeader
        eyebrow={isAr ? 'إدارة المتجر' : 'Store Management'}
        title={isAr ? 'إعدادات المتجر والتجهيز' : 'Store Setup & Settings'}
        description={
          isAr
            ? 'أكمل الهوية التجارية والعناوين وخيارات التوصيل والاستلام.'
            : 'Configure brand identity, store addresses, and delivery/pickup availability.'
        }
        leading={
          <span className="inline-flex size-9 items-center justify-center rounded-[var(--radius-control)] border border-border bg-card text-primary shadow-xs">
            <Settings className="size-4" aria-hidden="true" />
          </span>
        }
        actions={
          <Button size="sm" variant="outline" onClick={reloadSettings} disabled={loading}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        }
      />

      {settingsLoadError && (
        <SectionErrorState
          error={settingsLoadError}
          slug={slug}
          onRetry={reloadSettings}
          onNavigate={onNavigate}
        />
      )}
      {zonesLoadError && <ApiErrorBanner error={zonesLoadError} />}
      {productsLoadError && <ApiErrorBanner error={productsLoadError} />}
      {conflictError && (
        <ConcurrencyConflictBanner
          error={conflictError}
          onDismiss={() => setConflictError(null)}
          onRetryRefresh={() => {
            setServerSettings(null);
            reloadSettings();
          }}
        />
      )}
      <ApiErrorBanner error={error} />
      <OperationNoticeBanner message={feedback} onDismiss={() => setFeedback(null)} />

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

      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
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

      {(serverSettings?.currencyCode || serverSettings?.timeZoneId || store?.currencyCode) && (
        <dl className="grid grid-cols-2 gap-3 rounded-[var(--radius-card)] border border-border/70 bg-well/40 p-4 text-xs">
          <div className="space-y-1">
            <dt className="text-muted-foreground">{isAr ? 'العملة:' : 'Currency:'}</dt>
            <dd className="font-mono text-sm font-semibold text-foreground">
              {serverSettings?.currencyCode ?? store?.currencyCode}
            </dd>
          </div>
          {serverSettings?.timeZoneId && (
            <div className="space-y-1">
              <dt className="text-muted-foreground">{isAr ? 'المنطقة الزمنية:' : 'Time Zone:'}</dt>
              <dd className="truncate font-mono text-sm font-semibold text-foreground">{serverSettings.timeZoneId}</dd>
            </div>
          )}
        </dl>
      )}
      </aside>

      <div className="min-w-0 space-y-6 lg:order-1">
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
              <div className="flex items-center gap-4">
                <div className="flex size-16 shrink-0 items-center justify-center overflow-hidden rounded-[var(--radius-control)] border border-border bg-muted/40">
                  {safeLogoUrl && !logoFailed ? (
                    <img
                      src={safeLogoUrl}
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
                    placeholder="https://cdn.example.com/logo.png"
                  />
                </div>
              </div>
              {logoFailed && safeLogoUrl && (
                <p className="text-xs text-destructive">
                  {isAr ? 'تعذر تحميل معاينة الشعار من هذا الرابط.' : 'Could not load logo preview from this URL.'}
                </p>
              )}

              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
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
                <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="settingsPublicAddress">
                    {isAr ? 'العنوان العام (يظهر للعملاء)' : 'Public Address (customer-facing)'}
                  </Label>
                  <Textarea
                    id="settingsPublicAddress"
                    value={isOnlineOnly ? '' : publicAddress}
                    disabled={isOnlineOnly}
                    onChange={e => setPublicAddress(e.target.value)}
                    placeholder={
                      isOnlineOnly
                        ? (isAr
                            ? 'المتاجر الإلكترونية فقط لا تدعم عنوان زيارة عام.'
                            : 'Online-only stores do not support a public visit address.')
                        : undefined
                    }
                  />
                  {isOnlineOnly && (
                    <p className="text-xs text-muted-foreground">
                      {isAr
                        ? 'هذا المتجر من نوع «إلكتروني فقط»؛ لذلك يقتصر الحفظ هنا على عنوان التجهيز / المستودع الداخلي.'
                        : 'This store is Online-Only, so only the internal fulfillment address can be saved.'}
                    </p>
                  )}
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="settingsFulfillmentAddress">
                    {isAr ? 'عنوان التجهيز / المستودع (داخلي فقط)' : 'Fulfillment / Dispatch Address (internal only)'}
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
                      disabled={isOnlineOnly}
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

          <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
          <Card id="settingsBadgePolicyCard" className="h-full">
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
                <div className="grid grid-cols-1 gap-3">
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
                      {isAr ? 'الحد الأدنى لشارة الخصم (%، 0–90)' : 'Minimum discount badge (%, 0–90)'}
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

          <Card id="settingsInventoryPolicyCard" className="h-full">
            <CardHeader>
              <div className="flex items-center justify-between gap-2">
                <CardTitle className="flex items-center gap-2 text-base">
                  <span>{isAr ? 'سياسة تنبيهات المخزون' : 'Inventory Alert Policy'}</span>
                </CardTitle>
                {inventoryPolicyDirty && (
                  <Badge variant="warning">{isAr ? 'تغييرات غير محفوظة' : 'Unsaved changes'}</Badge>
                )}
              </div>
              <CardDescription>
                {isAr
                  ? 'حدد حد المخزون المنخفض المعتمد في لوحة التاجر وفلاتر المنتجات (0–1000 وحدة).'
                  : 'Configure the low-stock threshold used in Overview alerts and product filters (0–1000 units).'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSaveInventoryPolicy} className="space-y-3">
                <div className="space-y-1.5">
                  <Label htmlFor="lowStockThresholdInput">
                    {isAr ? 'حد المخزون المنخفض (بالوحدات، 0–1000)' : 'Low-stock threshold (units, 0–1000)'}
                  </Label>
                  <Input
                    id="lowStockThresholdInput"
                    type="number"
                    min={0}
                    max={1000}
                    value={lowStockThreshold}
                    onChange={e => setLowStockThreshold(e.target.value)}
                  />
                </div>
                <div className="flex flex-wrap gap-2">
                  <Button type="submit" disabled={savingInventoryPolicy || !inventoryPolicyValid}>
                    {savingInventoryPolicy
                      ? isAr
                        ? 'جارٍ الحفظ...'
                        : 'Saving...'
                      : isAr
                        ? 'حفظ حد المخزون'
                        : 'Save Inventory Policy'}
                  </Button>
                </div>
              </form>
            </CardContent>
          </Card>
          </div>
      </div>
      </div>
    </section>
  );
}
