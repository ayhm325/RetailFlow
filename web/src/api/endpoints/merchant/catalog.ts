import { apiRequest, apiRequestBlob } from '../../client';
import { enc } from '../shared';
import type {
  AddProductImageCommand,
  BulkCatalogStateCommand,
  BulkCatalogStateResponse,
  CreateBrandCommand,
  CreateCategoryCommand,
  CreateProductCommand,
  MerchantBrandDto,
  MerchantCategoryDto,
  MerchantPagedInventoryMovementsDto,
  MerchantPagedProductsDto,
  MerchantProductDto,
  MerchantProductImageDto,
  ProductStatus,
  SaveProductVariantsCommand,
  UpdateBrandCommand,
  UpdateCategoryCommand,
  UpdateProductCommand,
} from '../../contracts';
import type { MerchantProductsFilterParams, MerchantInventoryMovementsFilterParams } from './types';

export const merchantCatalogApi = {
  getCategories: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantCategoryDto[]>(`/api/stores/${enc(slug)}/merchant/categories`, { signal }),

  getCategoryById: (slug: string, categoryId: string, signal?: AbortSignal) =>
    apiRequest<MerchantCategoryDto>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      { signal }
    ),

  createCategory: (slug: string, payload: CreateCategoryCommand) =>
    apiRequest<MerchantCategoryDto>(`/api/stores/${enc(slug)}/merchant/categories`, {
      method: 'POST',
      body: payload,
    }),

  updateCategory: (
    slug: string,
    categoryId: string,
    payload: UpdateCategoryCommand,
    version?: string
  ) =>
    apiRequest<MerchantCategoryDto>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  deleteCategory: (slug: string, categoryId: string, version?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      {
        method: 'DELETE',
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  getBrands: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantBrandDto[]>(`/api/stores/${enc(slug)}/merchant/brands`, { signal }),

  getBrandById: (slug: string, brandId: string, signal?: AbortSignal) =>
    apiRequest<MerchantBrandDto>(
      `/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`,
      { signal }
    ),

  createBrand: (slug: string, payload: CreateBrandCommand) =>
    apiRequest<MerchantBrandDto>(`/api/stores/${enc(slug)}/merchant/brands`, {
      method: 'POST',
      body: payload,
    }),

  updateBrand: (slug: string, brandId: string, payload: UpdateBrandCommand, version?: string) =>
    apiRequest<MerchantBrandDto>(`/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  deleteBrand: (slug: string, brandId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`, {
      method: 'DELETE',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getProducts: (
    slug: string,
    status?: ProductStatus,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: MerchantProductsFilterParams
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) query.set('status', String(status));
    if (filters?.categoryId) query.set('categoryId', filters.categoryId);
    if (filters?.brandId) query.set('brandId', filters.brandId);
    if (filters?.availabilityStatus !== undefined && filters.availabilityStatus !== 0) {
      query.set('availabilityStatus', String(filters.availabilityStatus));
    }
    if (filters?.hasReservations !== undefined) {
      query.set('hasReservations', String(filters.hasReservations));
    }
    if (filters?.q?.trim()) query.set('q', filters.q.trim());
    return apiRequest<MerchantPagedProductsDto>(
      `/api/stores/${enc(slug)}/merchant/products?${query.toString()}`,
      { signal }
    );
  },

  getProductById: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}`,
      { signal }
    ),

  createProduct: (slug: string, payload: CreateProductCommand) =>
    apiRequest<MerchantProductDto>(`/api/stores/${enc(slug)}/merchant/products`, {
      method: 'POST',
      body: payload,
    }),

  updateProduct: (
    slug: string,
    productId: string,
    payload: UpdateProductCommand,
    version?: string
  ) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  saveProductVariants: (
    slug: string,
    productId: string,
    payload: SaveProductVariantsCommand,
    version?: string
  ) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/variants`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  setVariantInventory: (
    slug: string,
    productId: string,
    variantId: string,
    onHand: number,
    inventoryVersion?: string
  ) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/variants/${enc(variantId)}/inventory`,
      {
        method: 'PUT',
        body: { onHand },
        headers: inventoryVersion ? { 'If-Match': `"${inventoryVersion}"` } : undefined,
      }
    ),

  publishProduct: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/publish`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  moveProductToDraft: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/move-to-draft`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  archiveProduct: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/archive`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  setInventory: (slug: string, productId: string, onHand: number, expectedVersion?: string | null) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/inventory`, {
      method: 'PUT',
      body: { onHand },
      headers: expectedVersion ? { 'If-Match': `"${expectedVersion}"` } : undefined,
    }),
  getInventoryMovements: (
    slug: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: MerchantInventoryMovementsFilterParams
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (filters?.productId) query.set('productId', filters.productId);
    if (filters?.operationType) query.set('operationType', String(filters.operationType));
    if (filters?.orderId) query.set('orderId', filters.orderId);
    if (filters?.fromUtc) query.set('fromUtc', filters.fromUtc);
    if (filters?.toUtc) query.set('toUtc', filters.toUtc);
    if (filters?.q?.trim()) query.set('q', filters.q.trim());
    return apiRequest<MerchantPagedInventoryMovementsDto>(
      `/api/stores/${enc(slug)}/merchant/inventory/movements?${query.toString()}`,
      { signal }
    );
  },
  getProductImages: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<MerchantProductImageDto[]>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images`,
      { signal }
    ),

  addProductImage: (slug: string, productId: string, payload: AddProductImageCommand) =>
    apiRequest<MerchantProductImageDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images`,
      {
        method: 'POST',
        body: payload,
      }
    ),

  removeProductImage: (slug: string, productId: string, imageId: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images/${enc(imageId)}`,
      {
        method: 'DELETE',
      }
    ),
  bulkUpdateProductState: (slug: string, payload: BulkCatalogStateCommand) =>
    apiRequest<BulkCatalogStateResponse>(`/api/stores/${enc(slug)}/merchant/products/bulk-state`, {
      method: 'POST',
      body: payload,
    }),

  exportProductsCsv: (
    slug: string,
    filter: MerchantProductsFilterParams & { status?: ProductStatus },
    signal?: AbortSignal
  ) =>
    apiRequestBlob(`/api/stores/${enc(slug)}/merchant/products/export`, {
      method: 'POST',
      signal,
      body: {
        status: filter.status,
        categoryId: filter.categoryId,
        brandId: filter.brandId,
        availability: filter.availabilityStatus ?? 0,
        hasReservations: filter.hasReservations,
        query: filter.q,
      },
    }),
};
