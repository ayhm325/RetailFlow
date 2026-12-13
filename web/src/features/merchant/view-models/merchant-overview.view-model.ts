import { FulfillmentStatus, OrderStatus, type MerchantCategoryDto, type MerchantDeliveryZoneDto, type MerchantPagedProductsDto, type PagedOrdersResponse } from '@/api/contracts';
import { formatNumber } from '@/lib/format';
import type { OverviewSlice } from '../hooks/useMerchantOverviewData';

export interface MerchantOverviewActionItem {
  id: string;
  title: string;
  detail: string;
  actionLabel: string;
  href: string;
  tone: 'warning' | 'destructive';
}

export interface MerchantOverviewViewModel {
  enabledZonesCount: number;
  activeCategoriesCount: number;
  actionItems: MerchantOverviewActionItem[];
  allSlicesReady: boolean;
}

export function buildMerchantOverviewViewModel(input: {
  slug: string;
  isAr: boolean;
  locale: string;
  deliveryEnabled: boolean;
  productsSlice: OverviewSlice<MerchantPagedProductsDto>;
  ordersSlice: OverviewSlice<PagedOrdersResponse>;
  categoriesSlice: OverviewSlice<MerchantCategoryDto[]>;
  zonesSlice: OverviewSlice<MerchantDeliveryZoneDto[]>;
}): MerchantOverviewViewModel {
  const { slug, isAr, locale, deliveryEnabled, productsSlice, ordersSlice, categoriesSlice, zonesSlice } = input;
  const base = `/s/${encodeURIComponent(slug)}/merchant`;
  const enabledZonesCount = zonesSlice.data?.filter(zone => zone.isEnabled).length ?? 0;
  const activeCategoriesCount = categoriesSlice.data?.filter(category => category.isActive).length ?? 0;
  const actionItems: MerchantOverviewActionItem[] = [];

  if (ordersSlice.data && !ordersSlice.error) {
    const pendingInRecent = ordersSlice.data.items.filter(order => order.orderStatus === OrderStatus.Pending).length;
    if (pendingInRecent > 0) {
      actionItems.push({
        id: 'pending-orders',
        title: isAr
          ? `${formatNumber(pendingInRecent, locale)} طلبات قيد الانتظار (من أحدث الطلبات)`
          : `${formatNumber(pendingInRecent, locale)} pending ${pendingInRecent === 1 ? 'order' : 'orders'} in recent activity`,
        detail: isAr
          ? 'تحتاج إلى مراجعة وتأكيد التاجر للمتابعة في التنفيذ.'
          : 'Awaiting merchant confirmation before fulfillment preparation.',
        actionLabel: isAr ? 'مراجعة الطلبات' : 'Review Orders',
        href: `${base}/orders`,
        tone: 'warning',
      });
    }

    const failedInRecent = ordersSlice.data.items.filter(order => order.fulfillmentStatus === FulfillmentStatus.Failed).length;
    if (failedInRecent > 0) {
      actionItems.push({
        id: 'failed-deliveries',
        title: isAr
          ? `${formatNumber(failedInRecent, locale)} توصيل متعذّر يتطلب متابعة`
          : `${formatNumber(failedInRecent, locale)} failed ${failedInRecent === 1 ? 'delivery' : 'deliveries'} requiring follow-up`,
        detail: isAr
          ? 'تحقق من سبب التعذّر أو أعد المحاولة من قسم الطلبات.'
          : 'Inspect the failure reason or schedule recovery from Orders.',
        actionLabel: isAr ? 'فتح الطلبات' : 'Open Orders',
        href: `${base}/orders`,
        tone: 'destructive',
      });
    }
  }

  if (deliveryEnabled && zonesSlice.data && !zonesSlice.error && enabledZonesCount === 0) {
    actionItems.push({
      id: 'no-active-zones',
      title: isAr ? 'التوصيل مفعّل بدون مناطق توصيل نشطة' : 'Delivery is enabled with 0 active zones',
      detail: isAr
        ? 'أضف أو فعّل منطقة توصيل واحدة على الأقل ليتمكن العملاء من اختيار التوصيل.'
        : 'Enable at least one delivery zone so customers can complete delivery checkout.',
      actionLabel: isAr ? 'إعداد المناطق' : 'Configure Zones',
      href: `${base}/zones`,
      tone: 'warning',
    });
  }

  if (productsSlice.data && !productsSlice.error && productsSlice.data.totalCount === 0) {
    actionItems.push({
      id: 'empty-catalog',
      title: isAr ? 'الكتالوج لا يحتوي على منتجات بعد' : 'No products in catalog yet',
      detail: isAr
        ? 'أضف منتجاتك الأولى لتظهر في واجهة المتجر للعملاء.'
        : 'Add your first products to make items available on the storefront.',
      actionLabel: isAr ? 'إضافة منتج' : 'Add Product',
      href: `${base}/products`,
      tone: 'warning',
    });
  }

  const allSlicesReady = [ordersSlice, productsSlice, categoriesSlice, zonesSlice]
    .every(slice => !slice.loading && !slice.error);

  return { enabledZonesCount, activeCategoriesCount, actionItems, allSlicesReady };
}
