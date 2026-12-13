import { describe, expect, it } from 'vitest';
import { FulfillmentStatus, OrderStatus, type MerchantCategoryDto, type MerchantDeliveryZoneDto, type MerchantPagedProductsDto, type PagedOrdersResponse } from '@/api/contracts';
import type { OverviewSlice } from '../hooks/useMerchantOverviewData';
import { buildMerchantOverviewViewModel } from './merchant-overview.view-model';

const products: OverviewSlice<MerchantPagedProductsDto> = {
  loading: false,
  error: null,
  data: { page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] } as MerchantPagedProductsDto,
};
const orders: OverviewSlice<PagedOrdersResponse> = {
  loading: false,
  error: null,
  data: {
    page: 1,
    pageSize: 5,
    totalCount: 2,
    totalPages: 1,
    items: [
      { orderStatus: OrderStatus.Pending, fulfillmentStatus: FulfillmentStatus.Unfulfilled },
      { orderStatus: OrderStatus.Confirmed, fulfillmentStatus: FulfillmentStatus.Failed },
    ],
  } as PagedOrdersResponse,
};
const categories: OverviewSlice<MerchantCategoryDto[]> = {
  loading: false,
  error: null,
  data: [{ isActive: true }, { isActive: false }] as MerchantCategoryDto[],
};
const zones: OverviewSlice<MerchantDeliveryZoneDto[]> = {
  loading: false,
  error: null,
  data: [{ isEnabled: false }] as MerchantDeliveryZoneDto[],
};

describe('merchant overview view model', () => {
  it('derives action items only from successful, current slices', () => {
    const result = buildMerchantOverviewViewModel({
      slug: 'cedar',
      isAr: false,
      locale: 'en-US',
      deliveryEnabled: true,
      productsSlice: products,
      ordersSlice: orders,
      categoriesSlice: categories,
      zonesSlice: zones,
    });

    expect(result.enabledZonesCount).toBe(0);
    expect(result.activeCategoriesCount).toBe(1);
    expect(result.actionItems.map(item => item.id)).toEqual([
      'pending-orders',
      'failed-deliveries',
      'no-active-zones',
      'empty-catalog',
    ]);
    expect(result.actionItems.every(item => item.href.startsWith('/s/cedar/merchant/'))).toBe(true);
    expect(result.allSlicesReady).toBe(true);
  });

  it('does not report setup gaps from failed slices', () => {
    const result = buildMerchantOverviewViewModel({
      slug: 'cedar',
      isAr: true,
      locale: 'ar-JO',
      deliveryEnabled: true,
      productsSlice: { ...products, error: { message: 'failed' } as never },
      ordersSlice: { ...orders, error: { message: 'failed' } as never },
      categoriesSlice: categories,
      zonesSlice: { ...zones, error: { message: 'failed' } as never },
    });

    expect(result.actionItems).toHaveLength(0);
    expect(result.allSlicesReady).toBe(false);
  });

  it('does not warn about delivery zones when delivery is disabled', () => {
    const result = buildMerchantOverviewViewModel({
      slug: 'cedar',
      isAr: false,
      locale: 'en-US',
      deliveryEnabled: false,
      productsSlice: { ...products, data: { ...(products.data as object), totalCount: 3 } as MerchantPagedProductsDto },
      ordersSlice: { ...orders, data: { ...(orders.data as object), items: [] } as PagedOrdersResponse },
      categoriesSlice: categories,
      zonesSlice: zones,
    });

    expect(result.actionItems.some(item => item.id === 'no-active-zones')).toBe(false);
  });
});
