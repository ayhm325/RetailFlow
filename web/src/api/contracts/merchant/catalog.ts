import type { ProductStatus } from '../common';
import type { MerchantProductVariantOptionValueDto } from '../catalog';

export interface CreateCategoryCommand {
  name: string;
  slug: string;
  sortOrder?: number;
  isActive?: boolean;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface UpdateCategoryCommand {
  name: string;
  slug: string;
  sortOrder: number;
  isActive: boolean;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface MerchantCategoryDto {
  id: string;
  storeId: string;
  name: string;
  slug: string;
  sortOrder: number;
  isActive: boolean;
  version: string;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface CreateBrandCommand {
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive?: boolean;
  sortOrder?: number;
}

export interface UpdateBrandCommand {
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
}

export interface MerchantBrandDto {
  id: string;
  storeId: string;
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
  version: string;
  productCount?: number;
}

export interface ProductSpecificationInput {
  groupName: string;
  name: string;
  value: string;
  sortOrder?: number;
}

export interface CreateProductCommand {
  categoryId: string;
  name: string;
  description?: string | null;
  sku?: string | null;
  price: number;
  initialStatus?: ProductStatus;
  initialOnHand?: number;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
}

export interface MerchantProductOptionDto {
  id: string;
  name: string;
  sortOrder: number;
}

export interface MerchantProductVariantDto {
  id: string;
  productId: string;
  sku: string | null;
  combinationKey: string;
  optionSummary: string;
  price: number | null;
  effectivePrice: number;
  isActive: boolean;
  sortOrder: number;
  onHand: number;
  reserved: number;
  inventoryVersion?: string | null;
  version: string;
  optionValues: MerchantProductVariantOptionValueDto[];
}

export interface SaveProductVariantsCommand {
  hasVariants: boolean;
  options: Array<{ name: string; sortOrder: number }>;
  variants: Array<{
    id?: string | null;
    sku?: string | null;
    price?: number | null;
    isActive: boolean;
    sortOrder: number;
    onHand?: number | null;
    optionValues: Array<{ optionName: string; value: string }>;
    version?: string | null;
  }>;
}

export interface UpdateProductCommand {
  categoryId: string;
  name: string;
  description?: string | null;
  sku?: string | null;
  price: number;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
}

export interface MerchantProductDto {
  id: string;
  storeId: string;
  categoryId: string;
  name: string;
  description: string | null;
  sku: string | null;
  price: number;
  currencyCode: string;
  status: ProductStatus;
  onHand: number;
  reserved: number;
  inventoryVersion?: string | null;
  productVersion: string;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
  primaryImageUrl?: string | null;
}

export interface MerchantPagedProductsDto {
  items: MerchantProductDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AddProductImageCommand {
  imageUrl: string;
  sortOrder?: number;
  altText?: string | null;
}

export interface MerchantProductImageDto {
  id: string;
  storeId: string;
  productId: string;
  imageUrl: string;
  altText: string | null;
  sortOrder: number;
}

export const MerchantProductAvailabilityFilter = {
  All: 0,
  InStock: 1,
  OutOfStock: 2,
  LowStock: 3,
} as const;
export type MerchantProductAvailabilityFilter =
  (typeof MerchantProductAvailabilityFilter)[keyof typeof MerchantProductAvailabilityFilter];

export const BulkCatalogStateTarget = {
  Publish: 1,
  Draft: 2,
  Archive: 3,
} as const;
export type BulkCatalogStateTarget =
  (typeof BulkCatalogStateTarget)[keyof typeof BulkCatalogStateTarget];

export const BulkCatalogItemOutcomeStatus = {
  Succeeded: 1,
  NotFound: 2,
  Conflict412: 3,
  InvalidTransition: 4,
} as const;
export type BulkCatalogItemOutcomeStatus =
  (typeof BulkCatalogItemOutcomeStatus)[keyof typeof BulkCatalogItemOutcomeStatus];

export interface BulkCatalogStateCommand {
  targetState: BulkCatalogStateTarget;
  items: Array<{ productId: string; expectedVersion: string }>;
}

export interface BulkCatalogItemResultDto {
  productId: string;
  status: BulkCatalogItemOutcomeStatus;
  newVersion: string | null;
  errorMessage: string | null;
}

export interface BulkCatalogStateResponse {
  succeededCount: number;
  failedCount: number;
  results: BulkCatalogItemResultDto[];
}
