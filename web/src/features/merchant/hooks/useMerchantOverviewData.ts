import { useCallback, useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import type {
  MerchantCategoryDto,
  MerchantDeliveryZoneDto,
  MerchantOverviewSummaryDto,
  MerchantPagedProductsDto,
  OverviewCompareMode,
  OverviewDatePreset,
  OverviewTopProductsSort,
  PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { isAbortError, toApiError } from '../components/merchant-labels';

interface SettledSlice<T> {
  settledKey: string;
  settledContextKey?: string;
  data: T | null;
  error: ApiError | null;
}

const INITIAL_SETTLED: SettledSlice<never> = {
  settledKey: '',
  settledContextKey: '',
  data: null,
  error: null,
};

export interface OverviewSlice<T> {
  loading: boolean;
  data: T | null;
  error: ApiError | null;
}

export interface MerchantOverviewData {
  periodDays: 7 | 30 | 90;
  setPeriodDays: (days: 7 | 30 | 90) => void;
  preset: OverviewDatePreset;
  setPreset: (preset: OverviewDatePreset) => void;
  customFromDate: string;
  customToDate: string;
  setCustomRange: (fromDate: string, toDate: string) => void;
  compareMode: OverviewCompareMode;
  setCompareMode: (mode: OverviewCompareMode) => void;
  topProductsSort: OverviewTopProductsSort;
  setTopProductsSort: (sort: OverviewTopProductsSort) => void;
  summarySlice: OverviewSlice<MerchantOverviewSummaryDto>;
  productsSlice: OverviewSlice<MerchantPagedProductsDto>;
  ordersSlice: OverviewSlice<PagedOrdersResponse>;
  categoriesSlice: OverviewSlice<MerchantCategoryDto[]>;
  zonesSlice: OverviewSlice<MerchantDeliveryZoneDto[]>;
  customersSlice: OverviewSlice<{ registeredCustomers: number }>;
  refreshAll: () => void;
  retrySummary: () => void;
  retryProducts: () => void;
  retryOrders: () => void;
  retryCategories: () => void;
  retryZones: () => void;
  retryCustomers: () => void;
}

export function useMerchantOverviewData(slug: string): MerchantOverviewData {
  const [preset, setPresetState] = useState<OverviewDatePreset>('last30');
  const [customFromDate, setCustomFromDate] = useState<string>(() => {
    const d = new Date();
    d.setDate(d.getDate() - 29);
    return d.toISOString().slice(0, 10);
  });
  const [customToDate, setCustomToDate] = useState<string>(() => new Date().toISOString().slice(0, 10));
  const [compareMode, setCompareMode] = useState<OverviewCompareMode>('previous_period');
  const [topProductsSort, setTopProductsSort] = useState<OverviewTopProductsSort>('units');

  const periodDays: 7 | 30 | 90 =
    preset === 'last7' ? 7 : preset === 'last90' ? 90 : 30;
  const setPeriodDays = useCallback((days: 7 | 30 | 90) => {
    setPresetState(days === 7 ? 'last7' : days === 90 ? 'last90' : 'last30');
  }, []);
  const setPreset = useCallback((next: OverviewDatePreset) => {
    setPresetState(next);
  }, []);
  const setCustomRange = useCallback((fromDate: string, toDate: string) => {
    setCustomFromDate(fromDate);
    setCustomToDate(toDate);
    setPresetState('custom');
  }, []);
  const [summaryState, setSummaryState] =
    useState<SettledSlice<MerchantOverviewSummaryDto>>(INITIAL_SETTLED);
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

  const [summaryTick, setSummaryTick] = useState(0);
  const [productsTick, setProductsTick] = useState(0);
  const [ordersTick, setOrdersTick] = useState(0);
  const [categoriesTick, setCategoriesTick] = useState(0);
  const [zonesTick, setZonesTick] = useState(0);
  const [customersTick, setCustomersTick] = useState(0);

  const summaryContextKey = `${slug}:summary:${preset}:${preset === 'custom' ? `${customFromDate}:${customToDate}` : ''}:${compareMode}:${topProductsSort}`;
  const summaryKey = `${summaryContextKey}:${summaryTick}`;
  const productsKey = `${slug}:products:${productsTick}`;
  const ordersKey = `${slug}:orders:${ordersTick}`;
  const categoriesKey = `${slug}:categories:${categoriesTick}`;
  const zonesKey = `${slug}:zones:${zonesTick}`;
  const customersKey = `${slug}:customers:${customersTick}`;

  const summaryMatchesContext = summaryState.settledContextKey === summaryContextKey;
  const summarySlice = {
    loading: summaryState.settledKey !== summaryKey,
    data: summaryMatchesContext ? summaryState.data : null,
    error: summaryState.settledKey === summaryKey ? summaryState.error : null,
  };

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

  const retrySummary = useCallback(() => setSummaryTick(t => t + 1), []);
  const retryProducts = useCallback(() => setProductsTick(t => t + 1), []);
  const retryOrders = useCallback(() => setOrdersTick(t => t + 1), []);
  const retryCategories = useCallback(() => setCategoriesTick(t => t + 1), []);
  const retryZones = useCallback(() => setZonesTick(t => t + 1), []);
  const retryCustomers = useCallback(() => setCustomersTick(t => t + 1), []);

  const refreshAll = useCallback(() => {
    setSummaryTick(t => t + 1);
    setProductsTick(t => t + 1);
    setOrdersTick(t => t + 1);
    setCategoriesTick(t => t + 1);
    setZonesTick(t => t + 1);
    setCustomersTick(t => t + 1);
  }, []);

  useEffect(() => {
    if (typeof merchantApi.getOverviewSummary !== 'function') {
      return;
    }

    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getOverviewSummary(
        slug,
        {
          preset,
          fromDate: preset === 'custom' ? customFromDate : undefined,
          toDate: preset === 'custom' ? customToDate : undefined,
          compare: compareMode,
          topProductsSort,
        },
        controller.signal
      )
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setSummaryState({
          settledKey: summaryKey,
          settledContextKey: summaryContextKey,
          data,
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setSummaryState(prev => ({
          settledKey: summaryKey,
          settledContextKey: summaryContextKey,
          data: prev.settledContextKey === summaryContextKey ? prev.data : null,
          error: toApiError(err, 'Failed to load overview analytics'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, preset, customFromDate, customToDate, compareMode, topProductsSort, summaryContextKey, summaryKey]);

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
    periodDays,
    setPeriodDays,
    preset,
    setPreset,
    customFromDate,
    customToDate,
    setCustomRange,
    compareMode,
    setCompareMode,
    topProductsSort,
    setTopProductsSort,
    summarySlice,
    productsSlice,
    ordersSlice,
    categoriesSlice,
    zonesSlice,
    customersSlice,
    refreshAll,
    retrySummary,
    retryProducts,
    retryOrders,
    retryCategories,
    retryZones,
    retryCustomers,
  };
}
