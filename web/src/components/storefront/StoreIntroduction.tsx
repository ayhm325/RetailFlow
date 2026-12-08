import { useState } from 'react';
import { ArrowDown, Mail, MapPin, Phone, Store, Truck } from 'lucide-react';
import { StoreType, type PublicStoreIdentityDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { formatNumber } from '@/lib/format';

interface StoreIntroductionProps {
  store: PublicStoreIdentityDto;
  isAr: boolean;
  locale: string;
  totalCount?: number;
  onBrowseCatalog?: () => void;
}

export function StoreIntroduction({
  store,
  isAr,
  locale,
  totalCount,
  onBrowseCatalog,
}: StoreIntroductionProps) {
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const showLogo = Boolean(store.logoUrl && failedLogoUrl !== store.logoUrl);

  const safePrimaryColor =
    store.primaryColor && /^#[0-9a-fA-F]{3,8}$/.test(store.primaryColor.trim())
      ? store.primaryColor.trim()
      : null;

  const storeTypeLabel =
    store.storeType === StoreType.OnlineOnly
      ? isAr
        ? 'متجر إلكتروني'
        : 'Online Store'
      : isAr
        ? 'متجر فعلي وإلكتروني'
        : 'Physical & Online Store';

  return (
    <section
      aria-label={isAr ? 'مقدمة المتجر' : 'Store introduction'}
      className="relative overflow-hidden rounded-[var(--radius-card)] border border-border bg-card shadow-[var(--shadow-ambient)]"
    >
      <div
        className="h-1.5 w-full bg-primary"
        style={safePrimaryColor ? { backgroundColor: safePrimaryColor } : undefined}
        aria-hidden="true"
      />

      <div className="grid gap-6 p-5 sm:p-7 lg:grid-cols-12 lg:items-center lg:gap-8">
        <div className="flex flex-col gap-4 lg:col-span-8">
          <div className="flex flex-wrap items-center gap-4">
            {showLogo ? (
              <img
                src={store.logoUrl!}
                alt={store.storeName}
                onError={() => setFailedLogoUrl(store.logoUrl!)}
                className="size-16 shrink-0 rounded-[var(--radius-control)] border border-border bg-well object-cover sm:size-20"
              />
            ) : (
              <div
                className="flex size-16 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-border bg-primary/10 text-2xl font-bold text-primary sm:size-20"
                style={
                  safePrimaryColor
                    ? { backgroundColor: `${safePrimaryColor}14`, color: safePrimaryColor }
                    : undefined
                }
                aria-hidden="true"
              >
                {store.storeName.trim().slice(0, 1).toUpperCase()}
              </div>
            )}

            <div className="min-w-0 space-y-1.5">
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-[11px] font-semibold tracking-wider text-accent uppercase">
                  {storeTypeLabel}
                </span>
                <span className="text-border" aria-hidden="true">
                  •
                </span>
                <span className="text-xs font-medium text-muted-foreground">
                  <bdi dir="ltr">{store.currencyCode}</bdi>
                </span>
                {typeof totalCount === 'number' && totalCount > 0 && (
                  <>
                    <span className="text-border" aria-hidden="true">
                      •
                    </span>
                    <span className="text-xs font-medium text-muted-foreground tabular-nums">
                      {isAr
                        ? `${formatNumber(totalCount, locale)} منتج`
                        : `${formatNumber(totalCount, locale)} products`}
                    </span>
                  </>
                )}
              </div>

              <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
                {store.storeName}
              </h1>

              {store.publicAddress && (
                <p className="flex items-center gap-1.5 text-sm text-muted-foreground">
                  <MapPin className="size-4 shrink-0 text-accent" aria-hidden="true" />
                  <span>{store.publicAddress}</span>
                </p>
              )}
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2 pt-1">
            {store.deliveryEnabled && (
              <Badge variant="success" className="gap-1.5 px-3 py-1">
                <Truck className="size-3.5" aria-hidden="true" />
                {isAr ? 'توصيل متاح' : 'Delivery Enabled'}
              </Badge>
            )}
            {store.pickupEnabled && (
              <Badge variant="secondary" className="gap-1.5 border border-border px-3 py-1">
                <Store className="size-3.5 text-accent" aria-hidden="true" />
                {isAr ? 'استلام من المتجر' : 'Pickup Enabled'}
              </Badge>
            )}
            {onBrowseCatalog && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={onBrowseCatalog}
                className="ms-auto hidden gap-1.5 text-primary hover:bg-well sm:inline-flex"
              >
                <span>{isAr ? 'تصفح الكتالوج' : 'Browse Catalog'}</span>
                <ArrowDown className="size-3.5" aria-hidden="true" />
              </Button>
            )}
          </div>
        </div>

        {(store.contactPhone || store.contactEmail) && (
          <div className="rounded-[var(--radius-control)] border border-border bg-well/55 p-4 lg:col-span-4">
            <p className="mb-2.5 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
              {isAr ? 'معلومات التواصل' : 'Store Contact'}
            </p>
            <div className="space-y-2 text-sm text-foreground">
              {store.contactPhone && (
                <div className="flex items-center gap-2">
                  <Phone className="size-4 shrink-0 text-accent" aria-hidden="true" />
                  <bdi dir="ltr" className="truncate font-medium">
                    {store.contactPhone}
                  </bdi>
                </div>
              )}
              {store.contactEmail && (
                <div className="flex items-center gap-2">
                  <Mail className="size-4 shrink-0 text-accent" aria-hidden="true" />
                  <bdi dir="ltr" className="truncate font-medium">
                    {store.contactEmail}
                  </bdi>
                </div>
              )}
            </div>
          </div>
        )}
      </div>
    </section>
  );
}
