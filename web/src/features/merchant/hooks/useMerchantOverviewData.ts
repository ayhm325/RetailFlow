import { useCallback, useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import type {
  MerchantCategoryDto,
  MerchantDeliveryZoneDto,
  MerchantPagedProductsDto,
  PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { isAbortError, toApiError } from '../components/merchant-labels';

interface SettledSlice<T> {
  settledKey: string;
  data: T | null;
  error: ApiError | null;
}

const INITIAL_SETTLED: SettledSlice<never> = {
  settledKey: '',
  data: null,
  error: null,
};

export interface OverviewSlice<T> {
  loading: boolean;
  data: T | null;
  error: ApiError | null;
}

export interface MerchantOverviewData {
  productsSlice: OverviewSlice<MerchantPagedProductsDto>;
  ordersSlice: OverviewSlice<PagedOrdersResponse>;
  categoriesSlice: OverviewSlice<MerchantCategoryDto[]>;
  zonesSlice: OverviewSlice<MerchantDeliveryZoneDto[]>;
  customersSlice: OverviewSlice<{ registeredCustomers: number }>;
  refreshAll: () => void;
  retryProducts: () => void;
  retryOrders: () => void;
  retryCategories: () => void;
  retryZones: () => void;
  retryCustomers: () => void;
}

export function useMerchantOverviewData(slug: string): MerchantOverviewData {
  const [productsState, setProductsState] =
    useState<SettledSlice<MerchantPagedProductsDto>>(INITIAL_SETTLED);
  const [ordersState, setOrdersState] =
    useState<SettledSlice<PagedOrdersResponse>>(INITIAL_SETTLED);
  const [categoriesState, setCategoriesState] =
    useState<SettledSlice<MerchantCategoryDto[]>>(INITIAL_SETTLED);
  const [zonesState, setZonesState] =
    useState<SettledSlice<MerchantDeliveryZoneDto[]>>(INITIAL_SETTLED);
  const [customersState, setCustomersState] =
    useState<SettledSlice<{ registeredCustomers: number }>>(INITIAL_SETTLED);

  const [productsTick, setProductsTick] = useState(0);
  const [ordersTick, setOrdersTick] = useState(0);
  const [categoriesTick, setCategoriesTick] = useState(0);
  const [zonesTick, setZonesTick] = useState(0);
  const [customersTick, setCustomersTick] = useState(0);

  const productsKey = `${slug}:products:${productsTick}`;
  const ordersKey = `${slug}:orders:${ordersTick}`;
  const categoriesKey = `${slug}:categories:${categoriesTick}`;
  const zonesKey = `${slug}:zones:${zonesTick}`;
  const customersKey = `${slug}:customers:${customersTick}`;

  const productsSlice = {
    loading: productsState.settledKey !== productsKey,
    data: productsState.data,
    error: productsState.settledKey === productsKey ? productsState.error : null,
  };
  const ordersSlice = {
    loading: ordersState.settledKey !== ordersKey,
    data: ordersState.data,
    error: ordersState.settledKey === ordersKey ? ordersState.error : null,
  };
  const categoriesSlice = {
    loading: categoriesState.settledKey !== categoriesKey,
    data: categoriesState.data,
    error: categoriesState.settledKey === categoriesKey ? categoriesState.error : null,
  };
  const zonesSlice = {
    loading: zonesState.settledKey !== zonesKey,
    data: zonesState.data,
    error: zonesState.settledKey === zonesKey ? zonesState.error : null,
  };
  const customersSlice = {
    loading: customersState.settledKey !== customersKey,
    data: customersState.data,
    error: customersState.settledKey === customersKey ? customersState.error : null,
  };

  const retryProducts = useCallback(() => setProductsTick(t => t + 1), []);
  const retryOrders = useCallback(() => setOrdersTick(t => t + 1), []);
  const retryCategories = useCallback(() => setCategoriesTick(t => t + 1), []);
  const retryZones = useCallback(() => setZonesTick(t => t + 1), []);
  const retryCustomers = useCallback(() => setCustomersTick(t => t + 1), []);

  const refreshAll = useCallback(() => {
    setProductsTick(t => t + 1);
    setOrdersTick(t => t + 1);
    setCategoriesTick(t => t + 1);
    setZonesTick(t => t + 1);
    setCustomersTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getProducts(slug, undefined, 1, 5, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setProductsState({ settledKey: productsKey, data, error: null });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setProductsState(prev => ({
          settledKey: productsKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load products summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, productsKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getOrders(slug, 1, 5, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setOrdersState({ settledKey: ordersKey, data, error: null });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setOrdersState(prev => ({
          settledKey: ordersKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load orders summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, ordersKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getCategories(slug, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setCategoriesState({
          settledKey: categoriesKey,
          data: Array.isArray(data) ? data : [],
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setCategoriesState(prev => ({
          settledKey: categoriesKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load categories summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, categoriesKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getDeliveryZones(slug, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setZonesState({
          settledKey: zonesKey,
          data: Array.isArray(data) ? data : [],
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setZonesState(prev => ({
          settledKey: zonesKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load delivery zones summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, zonesKey]);


  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getCustomerCount(slug, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setCustomersState({
          settledKey: customersKey,
          data: typeof data?.registeredCustomers === 'number' ? data : { registeredCustomers: 0 },
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setCustomersState(prev => ({
          settledKey: customersKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load registered customers count'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, customersKey]);

  return {
    productsSlice,
    ordersSlice,
    categoriesSlice,
    zonesSlice,
    customersSlice,
    refreshAll,
    retryProducts,
    retryOrders,
    retryCategories,
    retryZones,
    retryCustomers,
  };
}
