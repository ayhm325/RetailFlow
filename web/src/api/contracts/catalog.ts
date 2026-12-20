import type { StoreType } from './common';

export interface PublicStoreIdentityDto {
  storeName: string;
  storeSlug: string;
  storeType: StoreType;
  currencyCode: string;
  logoUrl: string | null;
  primaryColor: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  publicAddress: string | null;
  newProductBadgeDays?: number;
  minDiscountBadgePercent?: number;
}

export interface PublicDeliveryZoneDto {
  id: string;
  name: string;
  flatFee: number;
}

export interface PublicDeliveryZonesResponse {
  storeName: string;
  storeSlug: string;
  currencyCode: string;
  deliveryEnabled: boolean;
  zones: PublicDeliveryZoneDto[];
}

export interface CatalogCategoryDto {
  id: string;
  name: string;
  slug: string;
  sortOrder: number;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  productCount?: number;
  nameAr?: string | null;
  iconKey?: string | null;
  featuredProductImageUrl?: string | null;
  productImageUrls?: string[] | null;
}

export interface StoreBrandDto {
  id: string;
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  productCount?: number;
}

export interface CatalogFacetValueDto {
  value: string;
  label: string;
  count: number;
}

export interface CatalogFilterFacetsDto {
  priceRange: { min: number; max: number };
  inStockCount?: number;
  outOfStockCount?: number;
  manufacturers: CatalogFacetValueDto[];
  cpuBrands: CatalogFacetValueDto[];
  gpuBrands: CatalogFacetValueDto[];
  ramCapacities: CatalogFacetValueDto[];
  ramTypes: CatalogFacetValueDto[];
  ssdCapacities: CatalogFacetValueDto[];
}

export interface CatalogCategoriesResponse {
  storeName: string;
  storeSlug: string;
  categories: CatalogCategoryDto[];
}

export interface CatalogProductSummaryDto {
  id: string;
  categoryId: string;
  categoryName: string;
  categorySlug: string;
  name: string;
  price: number;
  currencyCode: string;
  primaryImageUrl: string | null;
  isAvailable: boolean;
  brandName?: string | null;
  brandSlug?: string | null;
  regularPrice?: number | null;
  discountPercent?: number | null;
  rating?: number | null;
  reviewCount?: number;
  createdAtUtc?: string | null;
  shortDescription?: string | null;
  specifications?: Record<string, string | number | boolean | null> | null;
  isFeatured?: boolean;
  hasVariants?: boolean;
}

export interface CatalogProductsResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: CatalogProductSummaryDto[];
}

export interface CatalogProductImageDto {
  imageUrl: string;
  altText: string | null;
  sortOrder: number;
}

export interface CatalogProductDetailsDto {
  id: string;
  categoryId: string;
  categoryName: string;
  categorySlug: string;
  name: string;
  description: string | null;
  sku: string | null;
  price: number;
  currencyCode: string;
  isAvailable: boolean;
  images: CatalogProductImageDto[];
  brandName?: string | null;
  brandSlug?: string | null;
  regularPrice?: number | null;
  discountPercent?: number | null;
  rating?: number | null;
  reviewCount?: number;
  warranty?: string | null;
  features?: string[];
  isFeatured?: boolean;
  specificationGroups?: Array<{ title: string; items: Array<{ label: string; value: string }> }>;
  hasVariants?: boolean;
  options?: PublicProductOptionDto[] | null;
  variants?: PublicProductVariantDto[] | null;
}

export interface PublicProductOptionDto {
  id: string;
  name: string;
  sortOrder: number;
  values: string[];
}

export interface MerchantProductVariantOptionValueDto {
  optionId: string;
  optionName: string;
  value: string;
}

export interface PublicProductVariantDto {
  id: string;
  sku: string | null;
  combinationKey: string;
  optionSummary: string;
  price: number;
  compareAtPrice?: number | null;
  isActive: boolean;
  inStock: boolean;
  availableQuantity: number;
  optionValues: MerchantProductVariantOptionValueDto[];
}
