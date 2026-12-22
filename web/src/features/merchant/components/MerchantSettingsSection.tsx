import { AlertTriangle, RefreshCw, Settings } from 'lucide-react';
import type { PublicStoreIdentityDto } from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';
import { useMerchantSettingsData } from '../hooks/useMerchantSettingsData';
import { ConcurrencyConflictBanner, OperationNoticeBanner, SectionErrorState } from './MerchantFeedbackBanners';
import { MerchantSettingsChecklist } from './settings/MerchantSettingsChecklist';
import { MerchantSettingsForms } from './settings/MerchantSettingsForms';
import { MerchantSettingsPolicyCards } from './settings/MerchantSettingsPolicyCards';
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
  const s = useMerchantSettingsData({ slug, store, isAr, onRefreshStore });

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
          <Button size="sm" variant="outline" onClick={s.reloadSettings} disabled={s.loading}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        }
      />

      {s.settingsLoadError && (
        <SectionErrorState
          error={s.settingsLoadError}
          slug={slug}
          onRetry={s.reloadSettings}
          onNavigate={onNavigate}
        />
      )}
      {s.zonesLoadError && <ApiErrorBanner error={s.zonesLoadError} />}
      {s.productsLoadError && <ApiErrorBanner error={s.productsLoadError} />}
      {s.conflictError && (
        <ConcurrencyConflictBanner
          error={s.conflictError}
          onDismiss={() => s.setConflictError(null)}
          onRetryRefresh={() => {
            s.setServerSettings(null);
            s.reloadSettings();
          }}
        />
      )}
      <ApiErrorBanner error={s.error} />
      <OperationNoticeBanner message={s.feedback} onDismiss={() => s.setFeedback(null)} />

      {s.isDeliveryOn && s.enabledZonesCount === 0 && (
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
        <MerchantSettingsChecklist
          slug={slug}
          isAr={isAr}
          locale={locale}
          storeName={s.name}
          publicAddress={s.publicAddress}
          isDeliveryOn={s.isDeliveryOn}
          isPickupOn={s.isPickupOn}
          enabledZonesCount={s.enabledZonesCount}
          publishedCount={s.publishedCount}
          currencyCode={s.serverSettings?.currencyCode ?? store?.currencyCode}
          timeZoneId={s.serverSettings?.timeZoneId}
          onNavigate={onNavigate}
        />

        <div className="min-w-0 space-y-6 lg:order-1">
          <MerchantSettingsForms
            isAr={isAr}
            isOnlineOnly={s.isOnlineOnly}
            name={s.name}
            logoUrl={s.logoUrl}
            contactEmail={s.contactEmail}
            contactPhone={s.contactPhone}
            brandingValidation={s.brandingValidation}
            brandingDirty={s.brandingDirty}
            savingBranding={s.savingBranding}
            onNameChange={s.setName}
            onLogoUrlChange={s.setLogoUrl}
            onContactEmailChange={s.setContactEmail}
            onContactPhoneChange={s.setContactPhone}
            onResetBranding={s.resetBranding}
            onSaveBranding={s.handleSaveBranding}
            publicAddress={s.publicAddress}
            fulfillmentAddress={s.fulfillmentAddress}
            addressesDirty={s.addressesDirty}
            savingAddresses={s.savingAddresses}
            onPublicAddressChange={s.setPublicAddress}
            onFulfillmentAddressChange={s.setFulfillmentAddress}
            onResetAddresses={s.resetAddresses}
            onSaveAddresses={s.handleSaveAddresses}
            deliveryEnabled={s.deliveryEnabled}
            pickupEnabled={s.pickupEnabled}
            fulfillmentDirty={s.fulfillmentDirty}
            savingFulfillment={s.savingFulfillment}
            onDeliveryEnabledChange={s.setDeliveryEnabled}
            onPickupEnabledChange={s.setPickupEnabled}
            onResetFulfillment={s.resetFulfillment}
            onSaveFulfillment={s.handleSaveFulfillment}
          />

          <MerchantSettingsPolicyCards
            isAr={isAr}
            newProductBadgeDays={s.newProductBadgeDays}
            minDiscountBadgePercent={s.minDiscountBadgePercent}
            badgePolicyValid={s.badgePolicyValid}
            badgePolicyDirty={s.badgePolicyDirty}
            savingBadgePolicy={s.savingBadgePolicy}
            onNewProductBadgeDaysChange={s.setNewProductBadgeDays}
            onMinDiscountBadgePercentChange={s.setMinDiscountBadgePercent}
            onSaveBadgePolicy={s.handleSaveBadgePolicy}
            lowStockThreshold={s.lowStockThreshold}
            inventoryPolicyValid={s.inventoryPolicyValid}
            inventoryPolicyDirty={s.inventoryPolicyDirty}
            savingInventoryPolicy={s.savingInventoryPolicy}
            onLowStockThresholdChange={s.setLowStockThreshold}
            onSaveInventoryPolicy={s.handleSaveInventoryPolicy}
          />
        </div>
      </div>
    </section>
  );
}
