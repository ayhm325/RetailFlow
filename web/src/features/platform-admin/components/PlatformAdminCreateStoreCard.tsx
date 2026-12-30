import type { FormEvent } from 'react';
import { PackageCheck, PlusCircle, Store as StoreIcon, Truck } from 'lucide-react';
import { StoreType } from '@/api/contracts';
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

interface PlatformAdminCreateStoreCardProps {
  isAr: boolean;
  storeName: string;
  storeSlug: string;
  currencyCode: string;
  timeZoneId: string;
  storeType: StoreType;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  creatingStore: boolean;
  onStoreNameChange: (value: string) => void;
  onStoreSlugChange: (value: string) => void;
  onCurrencyCodeChange: (value: string) => void;
  onTimeZoneIdChange: (value: string) => void;
  onStoreTypeChange: (nextType: StoreType) => void;
  onDeliveryEnabledChange: (enabled: boolean) => void;
  onPickupEnabledChange: (enabled: boolean) => void;
  onSubmit: (e: FormEvent) => void;
}

export function PlatformAdminCreateStoreCard({
  isAr,
  storeName,
  storeSlug,
  currencyCode,
  timeZoneId,
  storeType,
  deliveryEnabled,
  pickupEnabled,
  creatingStore,
  onStoreNameChange,
  onStoreSlugChange,
  onCurrencyCodeChange,
  onTimeZoneIdChange,
  onStoreTypeChange,
  onDeliveryEnabledChange,
  onPickupEnabledChange,
  onSubmit,
}: PlatformAdminCreateStoreCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <span className="rf-admin-card-icon rf-admin-card-icon--teal" aria-hidden="true">
            <PlusCircle />
          </span>
          <span>{isAr ? 'إنشاء متجر جديد' : 'Create Store'}</span>
        </CardTitle>
        <CardDescription>
          {isAr
            ? 'ينشأ المتجر بحالة بانتظار الاعتماد دون اعتماد تلقائي أو إنشاء تاجر مسبقاً.'
            : 'Creates a store in PendingApproval status without auto-approving or creating users.'}
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={onSubmit} className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <p className="rf-admin-form-section sm:col-span-2 lg:col-span-3">
            {isAr ? 'هوية المتجر' : 'Store identity'}
          </p>
          <div className="space-y-1.5">
            <Label htmlFor="storeName">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
            <Input
              id="storeName"
              value={storeName}
              onChange={e => onStoreNameChange(e.target.value)}
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="storeSlug">{isAr ? 'الرابط المختصر' : 'Store Slug'}</Label>
            <Input
              id="storeSlug"
              dir="ltr"
              value={storeSlug}
              onChange={e => onStoreSlugChange(e.target.value)}
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="currencyCode">{isAr ? 'رمز العملة' : 'Currency Code'}</Label>
            <Input
              id="currencyCode"
              dir="ltr"
              value={currencyCode}
              onChange={e => onCurrencyCodeChange(e.target.value)}
              maxLength={3}
              required
            />
          </div>
          <p className="rf-admin-form-section pt-1 sm:col-span-2 lg:col-span-3">
            {isAr ? 'الإعدادات' : 'Settings'}
          </p>
          <div className="space-y-1.5">
            <Label htmlFor="timeZoneId">{isAr ? 'المنطقة الزمنية (IANA)' : 'TimeZoneId (IANA)'}</Label>
            <Input
              id="timeZoneId"
              dir="ltr"
              value={timeZoneId}
              onChange={e => onTimeZoneIdChange(e.target.value)}
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="storeType">{isAr ? 'نوع المتجر' : 'Store Type'}</Label>
            <Select
              value={String(storeType)}
              onValueChange={v => onStoreTypeChange(Number(v) as StoreType)}
            >
              <SelectTrigger id="storeType" className="w-full" aria-label={isAr ? 'نوع المتجر' : 'Store Type'}>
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
          </div>
          <div className="flex flex-wrap items-end gap-2 text-sm sm:pt-6">
            <label className="rf-admin-option">
              <Truck aria-hidden="true" />
              <input
                type="checkbox"
                checked={deliveryEnabled}
                onChange={e => onDeliveryEnabledChange(e.target.checked)}
              />
              <span>{isAr ? 'تفعيل التوصيل' : 'Delivery Enabled'}</span>
            </label>
            <label className="rf-admin-option">
              <PackageCheck aria-hidden="true" />
              <input
                type="checkbox"
                checked={storeType === StoreType.OnlineOnly ? false : pickupEnabled}
                disabled={storeType === StoreType.OnlineOnly}
                onChange={e => onPickupEnabledChange(e.target.checked)}
              />
              <span>{isAr ? 'تفعيل الاستلام' : 'Pickup Enabled'}</span>
            </label>
          </div>
          <div className="sm:col-span-2 lg:col-span-3">
            <Button type="submit" size="lg" className="min-w-44" disabled={creatingStore}>
              <StoreIcon aria-hidden="true" />
              {creatingStore
                ? isAr
                  ? 'جارٍ الإنشاء...'
                  : 'Creating Store...'
                : isAr
                  ? 'إنشاء المتجر'
                  : 'Create Store'}
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  );
}
