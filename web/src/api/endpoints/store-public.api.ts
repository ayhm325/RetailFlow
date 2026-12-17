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

export const storePublicApi = {
  getIdentity: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicStoreIdentityDto>(`/api/stores/${enc(slug)}`, { signal }),

  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicDeliveryZonesResponse>(`/api/stores/${enc(slug)}/delivery-zones`, { signal }),

  getCategories: (slug: string, signal?: AbortSignal) =>
    apiRequest<CatalogCategoriesResponse>(`/api/stores/${enc(slug)}/catalog/categories`, { signal }),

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
    return apiRequest<CatalogProductsResponse>(
      `/api/stores/${enc(slug)}/catalog/products${qs ? `?${qs}` : ''}`,
      { signal }
    );
  },

  getBrands: (slug: string, signal?: AbortSignal) =>
    apiRequest<StoreBrandDto[]>(`/api/stores/${enc(slug)}/catalog/brands`, { signal }),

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
