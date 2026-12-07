import { useEffect, useState, type FormEvent } from 'react';
import { AlertTriangle, CheckCircle2, Circle, MapPin, Palette, Settings, Truck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantDeliveryZoneDto,
  PublicStoreIdentityDto,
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
import { isAbortError, toApiError } from './merchant-labels';

interface MerchantSettingsSectionProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}

export function MerchantSettingsSection({
  slug,
  store,
  onNavigate,
}: MerchantSettingsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  // Branding state
  const [name, setName] = useState(store?.storeName ?? '');
  const [logoUrl, setLogoUrl] = useState(store?.logoUrl ?? '');
  const [primaryColor, setPrimaryColor] = useState(store?.primaryColor ?? '');
  const [contactEmail, setContactEmail] = useState(store?.contactEmail ?? '');
  const [contactPhone, setContactPhone] = useState(store?.contactPhone ?? '');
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

  useEffect(() => {
    const controller = new AbortController();
    merchantApi
      .getDeliveryZones(slug, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) setZones(res);
      })
      .catch(err => {
        if (!isAbortError(err) && !controller.signal.aborted) {
          setError(toApiError(err, 'Failed to load delivery zones.'));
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

  const checklistItems = [
    {
      id: 'branding',
      done: Boolean(name.trim()),
      label: isAr ? 'اسم المتجر وهويته الأساسية' : 'Store name and core brand identity',
    },
    {
      id: 'address',
      done: Boolean(publicAddress.trim()),
      label: isAr ? 'العنوان العام الظاهر للعملاء' : 'Public store address for customers',
    },
    {
      id: 'fulfillment',
      done: isDeliveryOn || isPickupOn,
      label: isAr ? 'تفعيل وسيلة استلام واحدة على الأقل (توصيل أو استلام)' : 'Enable at least one fulfillment mode (Delivery or Pickup)',
    },
    {
      id: 'zones',
      done: !isDeliveryOn || enabledZonesCount > 0,
      label: isAr
        ? 'إضافة منطقة توصيل مفعّلة واحدة على الأقل عند تفعيل التوصيل'
        : 'Configure at least one enabled delivery zone when Delivery is active',
    },
  ];

  const handleSaveBranding = async (e: FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;
    setSavingBranding(true);
    setError(null);
    setFeedback(null);
    try {
      await merchantApi.updateBranding(slug, {
        name: name.trim(),
        logoUrl: logoUrl.trim() || null,
        primaryColor: primaryColor.trim() || null,
        contactEmail: contactEmail.trim() || null,
        contactPhone: contactPhone.trim() || null,
      });
      setFeedback(isAr ? 'تم حفظ الهوية التجارية للمتجر.' : 'Store branding saved.');
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ الإعدادات.' : 'Failed to save settings.'));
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
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ الإعدادات.' : 'Failed to save settings.'));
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
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حفظ الإعدادات.' : 'Failed to save settings.'));
    } finally {
      setSavingFulfillment(false);
    }
  };

  return (
    <section className="space-y-6" aria-labelledby="merchant-settings-heading">
      <div className="flex flex-wrap items-center justify-between gap-2">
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
              ? `مناطق التوصيل المفعّلة: ${formatNumber(enabledZonesCount, locale)}`
              : `Enabled delivery zones: ${formatNumber(enabledZonesCount, locale)}`}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-2">
          {checklistItems.map(item => (
            <div key={item.id} className="flex items-center gap-2 text-sm">
              {item.done ? (
                <CheckCircle2 className="size-4 shrink-0 text-ok-ink" aria-hidden="true" />
              ) : (
                <Circle className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
              )}
              <span className={item.done ? 'text-foreground' : 'text-muted-foreground'}>
                {item.label}
              </span>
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
                <Label htmlFor="settingsLogoUrl">{isAr ? 'رابط الشعار (اختياري)' : 'Logo URL (optional)'}</Label>
                <Input
                  id="settingsLogoUrl"
                  value={logoUrl}
                  onChange={e => setLogoUrl(e.target.value)}
                  placeholder="https://..."
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="settingsPrimaryColor">{isAr ? 'اللون الأساسي (#Hex)' : 'Primary Color (#Hex)'}</Label>
                <Input
                  id="settingsPrimaryColor"
                  value={primaryColor}
                  onChange={e => setPrimaryColor(e.target.value)}
                  placeholder="#5B213A"
                />
              </div>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="settingsContactEmail">{isAr ? 'بريد التواصل' : 'Contact Email'}</Label>
                  <Input
                    id="settingsContactEmail"
                    type="email"
                    value={contactEmail}
                    onChange={e => setContactEmail(e.target.value)}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="settingsContactPhone">{isAr ? 'هاتف التواصل' : 'Contact Phone'}</Label>
                  <Input
                    id="settingsContactPhone"
                    value={contactPhone}
                    onChange={e => setContactPhone(e.target.value)}
                  />
                </div>
              </div>
              <Button type="submit" disabled={savingBranding || !name.trim()}>
                {savingBranding
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : isAr
                    ? 'حفظ الهوية'
                    : 'Save Branding'}
              </Button>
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
                    {isAr ? 'عنوان التجهيز / المستودع (داخلي)' : 'Fulfillment / Dispatch Address (internal)'}
                  </Label>
                  <Textarea
                    id="settingsFulfillmentAddress"
                    value={fulfillmentAddress}
                    onChange={e => setFulfillmentAddress(e.target.value)}
                  />
                </div>
                <Button type="submit" disabled={savingAddresses}>
                  {savingAddresses
                    ? isAr
                      ? 'جارٍ الحفظ...'
                      : 'Saving...'
                    : isAr
                      ? 'حفظ العناوين'
                      : 'Save Addresses'}
                </Button>
              </form>
            </CardContent>
          </Card>

          <Card>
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
                <Button type="submit" disabled={savingFulfillment}>
                  {savingFulfillment
                    ? isAr
                      ? 'جارٍ الحفظ...'
                      : 'Saving...'
                    : isAr
                      ? 'حفظ خيارات التنفيذ'
                      : 'Save Fulfillment Options'}
                </Button>
              </form>
            </CardContent>
          </Card>
        </div>
      </div>
    </section>
  );
}
