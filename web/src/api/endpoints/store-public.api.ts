import { apiRequest } from '../client';
import type {
  CatalogCategoriesResponse,
  CatalogFilterFacetsDto,
  CatalogProductDetailsDto,
  CatalogProductsResponse,
  CatalogSort,
  PublicDeliveryZonesResponse,
  PublicStoreIdentityDto,
  StoreBrandDto,
} from '../contracts';
import { enc } from './shared';

interface InFlightRequest<T> {
  controller: AbortController;
  subscribers: number;
  promise: Promise<T>;
}

const inFlightCategories = new Map<string, InFlightRequest<CatalogCategoriesResponse>>();
const inFlightBrands = new Map<string, InFlightRequest<StoreBrandDto[]>>();
const inFlightProducts = new Map<string, InFlightRequest<CatalogProductsResponse>>();

function getOrCreateInFlightRequest<T>(
  requests: Map<string, InFlightRequest<T>>,
  cacheKey: string,
  createRequest: (transportSignal: AbortSignal) => Promise<T>,
): InFlightRequest<T> {
  const existingRequest = requests.get(cacheKey);
  if (existingRequest) return existingRequest;

  const controller = new AbortController();
  const sharedRequest: InFlightRequest<T> = {
    controller,
    subscribers: 0,
    promise: createRequest(controller.signal),
  };
  sharedRequest.promise = sharedRequest.promise.finally(() => {
    // Do not let an older request remove a newer request for the same store.
    if (requests.get(cacheKey) === sharedRequest) {
      requests.delete(cacheKey);
    }
  });
  requests.set(cacheKey, sharedRequest);
  return sharedRequest;
}

function coalesceInFlightRequest<T>(
  requests: Map<string, InFlightRequest<T>>,
  cacheKey: string,
  signal: AbortSignal | undefined,
  createRequest: (transportSignal: AbortSignal) => Promise<T>,
): Promise<T> {
  if (signal?.aborted) {
    return Promise.reject(new DOMException('The operation was aborted', 'AbortError'));
  }

  const sharedRequest = getOrCreateInFlightRequest(requests, cacheKey, createRequest);
  sharedRequest.subscribers += 1;

  return new Promise((resolve, reject) => {
    let active = true;

    const release = () => {
      if (!active) return;
      active = false;
      signal?.removeEventListener('abort', handleAbort);
      sharedRequest.subscribers -= 1;

      if (sharedRequest.subscribers === 0 && requests.get(cacheKey) === sharedRequest) {
        // StrictMode may immediately re-run an Effect after cleanup. Defer
        // transport cancellation so the replacement subscriber can rejoin.
        queueMicrotask(() => {
          if (sharedRequest.subscribers === 0 && requests.get(cacheKey) === sharedRequest) {
            requests.delete(cacheKey);
            sharedRequest.controller.abort();
          }
        });
      }
    };

    const handleAbort = () => {
      release();
      reject(new DOMException('The operation was aborted', 'AbortError'));
    };

    signal?.addEventListener('abort', handleAbort, { once: true });
    if (signal?.aborted) {
      handleAbort();
      return;
    }

    sharedRequest.promise.then(
      value => {
        if (!active) return;
        release();
        resolve(value);
      },
      error => {
        if (!active) return;
        release();
        reject(error);
      },
    );
  });
}

function storeRequestKey(slug: string): string {
  return slug.trim().toLowerCase();
}

export const storePublicApi = {
  getIdentity: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicStoreIdentityDto>(`/api/stores/${enc(slug)}`, { signal }),

  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicDeliveryZonesResponse>(`/api/stores/${enc(slug)}/delivery-zones`, { signal }),

  getCategories: (slug: string, signal?: AbortSignal) =>
    coalesceInFlightRequest(
      inFlightCategories,
      storeRequestKey(slug),
      signal,
      transportSignal => apiRequest<CatalogCategoriesResponse>(
        `/api/stores/${enc(slug)}/catalog/categories`,
        { signal: transportSignal },
      ),
    ),

  getProducts: (
    slug: string,
    params: {
      page?: number;
      pageSize?: number;
      search?: string;
      categorySlug?: string;
      sort?: CatalogSort;
      minPrice?: number;
      maxPrice?: number;
      inStock?: boolean;
      manufacturer?: string[];
      cpuBrand?: string[];
      gpuBrand?: string[];
      ramCapacity?: string[];
      ramType?: string[];
      ssdCapacity?: string[];
      brandSlug?: string;
      onSale?: boolean;
      featuredOnly?: boolean;
      seed?: number;
    },
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams();
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.categorySlug) query.set('categorySlug', params.categorySlug);
    if (params.sort) query.set('sort', params.sort);
    if (params.seed !== undefined) query.set('seed', String(params.seed));
    if (params.minPrice !== undefined) query.set('minPrice', String(params.minPrice));
    if (params.maxPrice !== undefined) query.set('maxPrice', String(params.maxPrice));
    if (params.inStock !== undefined) query.set('inStock', String(params.inStock));
    for (const value of params.manufacturer ?? []) query.append('manufacturer', value);
    for (const value of params.cpuBrand ?? []) query.append('cpuBrand', value);
    for (const value of params.gpuBrand ?? []) query.append('gpuBrand', value);
    for (const value of params.ramCapacity ?? []) query.append('ramCapacity', value);
    for (const value of params.ramType ?? []) query.append('ramType', value);
    for (const value of params.ssdCapacity ?? []) query.append('ssdCapacity', value);
    if (params.brandSlug) query.set('brandSlug', params.brandSlug);
    if (params.onSale !== undefined) query.set('onSale', String(params.onSale));
    if (params.featuredOnly !== undefined) query.set('featuredOnly', String(params.featuredOnly));
    const qs = query.toString();
    const normalizedSlug = storeRequestKey(slug);
    const path = `/api/stores/${enc(normalizedSlug)}/catalog/products${qs ? `?${qs}` : ''}`;
    return coalesceInFlightRequest(
      inFlightProducts,
      `${normalizedSlug}:${path}`,
      signal,
      transportSignal => apiRequest<CatalogProductsResponse>(path, { signal: transportSignal }),
    );
  },

  getBrands: (slug: string, signal?: AbortSignal) =>
    coalesceInFlightRequest(
      inFlightBrands,
      storeRequestKey(slug),
      signal,
      transportSignal => apiRequest<StoreBrandDto[]>(
        `/api/stores/${enc(slug)}/catalog/brands`,
        { signal: transportSignal },
      ),
    ),

  getCatalogFilters: (slug: string, categorySlug?: string, signal?: AbortSignal) => {
    const query = categorySlug ? `?categorySlug=${enc(categorySlug)}` : '';
    return apiRequest<CatalogFilterFacetsDto>(`/api/stores/${enc(slug)}/catalog/filters${query}`, { signal });
  },

  getProductDetails: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<CatalogProductDetailsDto>(
      `/api/stores/${enc(slug)}/catalog/products/${enc(productId)}`,
      { signal }
    ),
};
