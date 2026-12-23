import type { FormEvent } from 'react';
import { MapPin, Palette, RotateCcw, Store, Truck } from 'lucide-react';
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
import { MAX_STORE_LOGO_URL_LENGTH } from '../../hooks/useMerchantSettingsData';

export function MerchantSettingsForms({
  isAr,
  isOnlineOnly,
  name,
  logoUrl,
  contactEmail,
  contactPhone,
  brandingValidation,
  brandingDirty,
  savingBranding,
  onNameChange,
  onLogoUrlChange,
  onContactEmailChange,
  onContactPhoneChange,
  onResetBranding,
  onSaveBranding,
  publicAddress,
  fulfillmentAddress,
  addressesDirty,
  savingAddresses,
  onPublicAddressChange,
  onFulfillmentAddressChange,
  onResetAddresses,
  onSaveAddresses,
  deliveryEnabled,
  pickupEnabled,
  fulfillmentDirty,
  savingFulfillment,
  onDeliveryEnabledChange,
  onPickupEnabledChange,
  onResetFulfillment,
  onSaveFulfillment,
}: {
  isAr: boolean;
  isOnlineOnly: boolean;
  name: string;
  logoUrl: string;
  contactEmail: string;
  contactPhone: string;
  brandingValidation: string | null;
  brandingDirty: boolean;
  savingBranding: boolean;
  onNameChange: (value: string) => void;
  onLogoUrlChange: (value: string) => void;
  onContactEmailChange: (value: string) => void;
  onContactPhoneChange: (value: string) => void;
  onResetBranding: () => void;
  onSaveBranding: (e: FormEvent) => void;
  publicAddress: string;
  fulfillmentAddress: string;
  addressesDirty: boolean;
  savingAddresses: boolean;
  onPublicAddressChange: (value: string) => void;
  onFulfillmentAddressChange: (value: string) => void;
  onResetAddresses: () => void;
  onSaveAddresses: (e: FormEvent) => void;
  deliveryEnabled: 'true' | 'false';
  pickupEnabled: 'true' | 'false';
  fulfillmentDirty: boolean;
  savingFulfillment: boolean;
  onDeliveryEnabledChange: (value: 'true' | 'false') => void;
  onPickupEnabledChange: (value: 'true' | 'false') => void;
  onResetFulfillment: () => void;
  onSaveFulfillment: (e: FormEvent) => void;
}) {
  return (
    <>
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
          <form onSubmit={onSaveBranding} className="flex flex-col gap-3">
            {brandingValidation && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {brandingValidation}
              </p>
            )}
            <div className="flex items-center gap-4">
              <div className="flex size-16 shrink-0 items-center justify-center overflow-hidden rounded-[var(--radius-control)] border border-border bg-muted/40">
                <Store className="size-5 text-muted-foreground" aria-hidden="true" />
              </div>
              <div className="flex min-w-0 flex-1 flex-col gap-1">
                <Label htmlFor="settingsLogoUrl">{isAr ? 'رابط الشعار (URL)' : 'Logo URL'}</Label>
                <Input
                  id="settingsLogoUrl"
                  dir="ltr"
                  maxLength={MAX_STORE_LOGO_URL_LENGTH}
                  value={logoUrl}
                  onChange={e => onLogoUrlChange(e.target.value)}
                  placeholder="https://cdn.example.com/logo.png"
                />
              </div>
            </div>
            <p className="text-xs text-muted-foreground">
              {isAr ? 'تظهر صورة الشعار في المتجر العام بعد الحفظ.' : 'The logo is displayed on the public storefront after saving.'}
            </p>

            <div className="grid grid-cols-1 gap-3 lg:grid-cols-3">
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="settingsBrandName">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
                <Input
                  id="settingsBrandName"
                  value={name}
                  onChange={e => onNameChange(e.target.value)}
                  required
                />
              </div>
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="settingsContactEmail">{isAr ? 'بريد التواصل' : 'Contact Email'}</Label>
                <Input
                  id="settingsContactEmail"
                  type="email"
                  dir="ltr"
                  value={contactEmail}
                  onChange={e => onContactEmailChange(e.target.value)}
                />
              </div>
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="settingsContactPhone">{isAr ? 'هاتف التواصل' : 'Contact Phone'}</Label>
                <Input
                  id="settingsContactPhone"
                  dir="ltr"
                  value={contactPhone}
                  onChange={e => onContactPhoneChange(e.target.value)}
                />
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              <Button type="submit" disabled={savingBranding || !name.trim()}>
                {savingBranding
                  ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                  : isAr ? 'حفظ الهوية' : 'Save Branding'}
              </Button>
              {brandingDirty && (
                <Button type="button" variant="outline" onClick={onResetBranding}>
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
          <form onSubmit={onSaveAddresses} className="flex flex-col gap-3">
            <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="settingsPublicAddress">
                  {isAr ? 'العنوان العام (يظهر للعملاء)' : 'Public Address (customer-facing)'}
                </Label>
                <Textarea
                  id="settingsPublicAddress"
                  value={isOnlineOnly ? '' : publicAddress}
                  disabled={isOnlineOnly}
                  onChange={e => onPublicAddressChange(e.target.value)}
                  placeholder={
                    isOnlineOnly
                      ? isAr
                        ? 'المتاجر الإلكترونية فقط لا تدعم عنوان زيارة عام.'
                        : 'Online-only stores do not support a public visit address.'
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
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="settingsFulfillmentAddress">
                  {isAr ? 'عنوان التجهيز / المستودع (داخلي فقط)' : 'Fulfillment / Dispatch Address (internal only)'}
                </Label>
                <Textarea
                  id="settingsFulfillmentAddress"
                  value={fulfillmentAddress}
                  onChange={e => onFulfillmentAddressChange(e.target.value)}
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
                  ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                  : isAr ? 'حفظ العناوين' : 'Save Addresses'}
              </Button>
              {addressesDirty && (
                <Button type="button" variant="outline" onClick={onResetAddresses}>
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
          <form onSubmit={onSaveFulfillment} className="flex flex-col gap-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="flex flex-col gap-1.5">
                <Label>{isAr ? 'التوصيل' : 'Delivery'}</Label>
                <Select
                  value={deliveryEnabled}
                  onValueChange={v => onDeliveryEnabledChange(v as 'true' | 'false')}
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
              <div className="flex flex-col gap-1.5">
                <Label>{isAr ? 'الاستلام من المتجر' : 'Store Pickup'}</Label>
                <Select
                  value={pickupEnabled}
                  onValueChange={v => onPickupEnabledChange(v as 'true' | 'false')}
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
                  ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                  : isAr ? 'حفظ خيارات التنفيذ' : 'Save Fulfillment Options'}
              </Button>
              {fulfillmentDirty && (
                <Button type="button" variant="outline" onClick={onResetFulfillment}>
                  <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
                  {isAr ? 'تراجع' : 'Reset'}
                </Button>
              )}
            </div>
          </form>
        </CardContent>
      </Card>
    </>
  );
}
