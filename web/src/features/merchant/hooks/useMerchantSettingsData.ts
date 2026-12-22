import { useCallback, useEffect, useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  StoreType,
  type MerchantDeliveryZoneDto,
  type MerchantStoreSettingsDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { getSafeImageUrl } from '@/lib/url-safety';
import { isAbortError, isConcurrencyConflictError, toApiError } from '../components/merchant-labels';

export const MAX_STORE_LOGO_URL_LENGTH = 500;

export function useMerchantSettingsData({
  slug,
  store,
  isAr,
  onRefreshStore,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  isAr: boolean;
  onRefreshStore?: () => void;
}) {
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

  const [name, setName] = useState(store?.storeName ?? '');
  const [logoUrl, setLogoUrl] = useState(store?.logoUrl ?? '');
  const [contactEmail, setContactEmail] = useState(store?.contactEmail ?? '');
  const [contactPhone, setContactPhone] = useState(store?.contactPhone ?? '');
  const [brandingValidation, setBrandingValidation] = useState<string | null>(null);
  const [savingBranding, setSavingBranding] = useState(false);

  const isOnlineOnly = (serverSettings?.storeType ?? store?.storeType) === StoreType.OnlineOnly;
  const [publicAddress, setPublicAddress] = useState(store?.publicAddress ?? '');
  const [fulfillmentAddress, setFulfillmentAddress] = useState('');
  const [savingAddresses, setSavingAddresses] = useState(false);

  const [deliveryEnabled, setDeliveryEnabled] = useState<'true' | 'false'>(
    store?.deliveryEnabled ? 'true' : 'false'
  );
  const [pickupEnabled, setPickupEnabled] = useState<'true' | 'false'>(
    store?.pickupEnabled ? 'true' : 'false'
  );
  const [savingFulfillment, setSavingFulfillment] = useState(false);

  const [newProductBadgeDays, setNewProductBadgeDays] = useState(
    String(store?.newProductBadgeDays ?? 14)
  );
  const [minDiscountBadgePercent, setMinDiscountBadgePercent] = useState(
    String(store?.minDiscountBadgePercent ?? 5)
  );
  const [savingBadgePolicy, setSavingBadgePolicy] = useState(false);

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

  const runSave = async (
    versionMissing: boolean,
    versionError: string,
    setSaving: (saving: boolean) => void,
    fallbackError: string,
    action: () => Promise<void>
  ) => {
    if (versionMissing) {
      setError(toApiError(new Error(versionError), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.'));
      return;
    }
    setSaving(true);
    setError(null);
    setConflictError(null);
    setFeedback(null);
    try {
      await action();
    } catch (err) {
      const apiError = toApiError(err, fallbackError);
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setError(apiError);
    } finally {
      setSaving(false);
    }
  };

  const handleSaveBranding = async (e: FormEvent) => {
    e.preventDefault();
    if (!serverSettings?.storeVersion) {
      setError(toApiError(new Error('Store version unavailable.'), isAr ? 'أعد تحميل إعدادات المتجر قبل الحفظ.' : 'Reload store settings before saving.'));
      return;
    }
    setBrandingValidation(null);
    if (!name.trim()) {
      setBrandingValidation(isAr ? 'اسم المتجر مطلوب.' : 'Store name is required.');
      return;
    }
    const trimmedLogo = logoUrl.trim();
    if (trimmedLogo.length > MAX_STORE_LOGO_URL_LENGTH) {
      setBrandingValidation(
        isAr
          ? `رابط الشعار يجب ألا يتجاوز ${MAX_STORE_LOGO_URL_LENGTH} حرفاً.`
          : `Logo URL must not exceed ${MAX_STORE_LOGO_URL_LENGTH} characters.`
      );
      return;
    }
    const safeLogo = getSafeImageUrl(trimmedLogo);
    if (trimmedLogo && !safeLogo) {
      setBrandingValidation(
        isAr
          ? 'رابط الشعار يجب أن يكون HTTPS أو مساراً محلياً آمناً يبدأ بـ /.'
          : 'Logo URL must be HTTPS or a safe same-origin path starting with /.'
      );
      return;
    }

    await runSave(false, 'Store version unavailable.', setSavingBranding, isAr ? 'تعذر حفظ الهوية.' : 'Failed to save branding.', async () => {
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
      if (updated) setServerSettings(updated);
      setFeedback(isAr ? 'تم حفظ الهوية التجارية للمتجر.' : 'Store branding saved.');
      onRefreshStore?.();
    });
  };

  const handleSaveAddresses = async (e: FormEvent) => {
    e.preventDefault();
    await runSave(!serverSettings?.settingsVersion, 'Settings version unavailable.', setSavingAddresses, isAr ? 'تعذر حفظ العناوين.' : 'Failed to save addresses.', async () => {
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
    });
  };

  const handleSaveFulfillment = async (e: FormEvent) => {
    e.preventDefault();
    await runSave(!serverSettings?.settingsVersion, 'Settings version unavailable.', setSavingFulfillment, isAr ? 'تعذر حفظ خيارات التنفيذ.' : 'Failed to save fulfillment options.', async () => {
      const updated = await merchantApi.updateFulfillmentOptions(
        slug,
        { deliveryEnabled: isDeliveryOn, pickupEnabled: isPickupOn },
        serverSettings?.settingsVersion
      );
      if (updated) setServerSettings(updated);
      setFeedback(isAr ? 'تم حفظ خيارات التوصيل والاستلام.' : 'Fulfillment options saved.');
      onRefreshStore?.();
    });
  };

  const handleSaveBadgePolicy = async (e: FormEvent) => {
    e.preventDefault();
    if (!badgePolicyValid && serverSettings?.settingsVersion) return;
    await runSave(!serverSettings?.settingsVersion, 'Settings version unavailable.', setSavingBadgePolicy, isAr ? 'تعذر حفظ سياسة الشارات.' : 'Failed to save badge policy.', async () => {
      const updated = await merchantApi.updateBadgePolicy(
        slug,
        { newProductBadgeDays: parsedNewDays, minDiscountBadgePercent: parsedMinDiscount },
        serverSettings?.settingsVersion
      );
      if (updated) setServerSettings(updated);
      setFeedback(isAr ? 'تم حفظ سياسة شارات المنتجات.' : 'Product badge policy saved.');
      onRefreshStore?.();
    });
  };

  const handleSaveInventoryPolicy = async (e: FormEvent) => {
    e.preventDefault();
    if (!inventoryPolicyValid && serverSettings?.settingsVersion) return;
    await runSave(!serverSettings?.settingsVersion, 'Settings version unavailable.', setSavingInventoryPolicy, isAr ? 'تعذر حفظ حد المخزون.' : 'Failed to save inventory policy.', async () => {
      const updated = await merchantApi.updateInventoryPolicy(
        slug,
        { lowStockThreshold: parsedLowStockThreshold },
        serverSettings?.settingsVersion
      );
      if (updated) {
        setServerSettings(updated);
        setSavedLowStockThreshold(updated.lowStockThreshold);
      } else {
        setSavedLowStockThreshold(parsedLowStockThreshold);
      }
      setFeedback(isAr ? 'تم حفظ حد تنبيه المخزون المنخفض.' : 'Low-stock threshold saved.');
    });
  };

  return {
    serverSettings,
    setServerSettings,
    publishedCount,
    loading,
    zonesLoadError,
    productsLoadError,
    settingsLoadError,
    error,
    conflictError,
    setConflictError,
    feedback,
    setFeedback,
    reloadSettings,
    enabledZonesCount,
    isOnlineOnly,
    isDeliveryOn,
    isPickupOn,
    name,
    setName,
    logoUrl,
    setLogoUrl,
    contactEmail,
    setContactEmail,
    contactPhone,
    setContactPhone,
    brandingValidation,
    brandingDirty,
    savingBranding,
    resetBranding,
    handleSaveBranding,
    publicAddress,
    setPublicAddress,
    fulfillmentAddress,
    setFulfillmentAddress,
    addressesDirty,
    savingAddresses,
    resetAddresses,
    handleSaveAddresses,
    deliveryEnabled,
    setDeliveryEnabled,
    pickupEnabled,
    setPickupEnabled,
    fulfillmentDirty,
    savingFulfillment,
    resetFulfillment,
    handleSaveFulfillment,
    newProductBadgeDays,
    setNewProductBadgeDays,
    minDiscountBadgePercent,
    setMinDiscountBadgePercent,
    badgePolicyValid,
    badgePolicyDirty,
    savingBadgePolicy,
    handleSaveBadgePolicy,
    lowStockThreshold,
    setLowStockThreshold,
    inventoryPolicyValid,
    inventoryPolicyDirty,
    savingInventoryPolicy,
    handleSaveInventoryPolicy,
  };
}
