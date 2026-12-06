export const AppRole = {
  Customer: 1,
  MerchantOwner: 2,
  PlatformAdmin: 3,
} as const;
export type AppRole = (typeof AppRole)[keyof typeof AppRole];

export const StoreType = {
  Physical: 1,
  OnlineOnly: 2,
} as const;
export type StoreType = (typeof StoreType)[keyof typeof StoreType];

export const ProductStatus = {
  Draft: 1,
  Published: 2,
  Archived: 3,
} as const;
export type ProductStatus = (typeof ProductStatus)[keyof typeof ProductStatus];

export const OrderStatus = {
  Pending: 1,
  Confirmed: 2,
  Completed: 3,
  Rejected: 4,
  Cancelled: 5,
} as const;
export type OrderStatus = (typeof OrderStatus)[keyof typeof OrderStatus];

export const FulfillmentMode = {
  Delivery: 1,
  Pickup: 2,
} as const;
export type FulfillmentMode = (typeof FulfillmentMode)[keyof typeof FulfillmentMode];

export const FulfillmentStatus = {
  Unfulfilled: 1,
  Preparing: 2,
  OutForDelivery: 3,
  ReadyForPickup: 4,
  Delivered: 5,
  PickedUp: 6,
  Failed: 7,
  Cancelled: 8,
} as const;
export type FulfillmentStatus = (typeof FulfillmentStatus)[keyof typeof FulfillmentStatus];

export const PaymentStatus = {
  Pending: 1,
  Collected: 2,
  Voided: 3,
} as const;
export type PaymentStatus = (typeof PaymentStatus)[keyof typeof PaymentStatus];

export type CatalogSort = 'newest' | 'price_asc' | 'price_desc' | 'name_asc' | 'name_desc';

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface RegisterCustomerResponse {
  message: string;
}

export interface AuthenticatedUserDto {
  userId: string;
  storeId: string | null;
  email: string;
  displayName: string;
  role: AppRole;
  mfaRequiredForPlatformAccess?: boolean;
}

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
}

export interface CartItemDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  isAvailable: boolean;
}

export interface CartDto {
  storeId: string;
  customerId: string;
  currencyCode: string;
  subtotal: number;
  items: CartItemDto[];
  version?: string;
}

export interface OrderItemDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

export interface OrderDto {
  id: string;
  storeId: string;
  customerId: string;
  orderNumber: string;
  fulfillmentMode: FulfillmentMode;
  orderStatus: OrderStatus;
  fulfillmentStatus: FulfillmentStatus;
  paymentStatus: PaymentStatus;
  currencyCode: string;
  subtotal: number;
  deliveryFee: number;
  total: number;
  deliveryZoneId: string | null;
  deliveryZoneName: string | null;
  deliveryAddress: string | null;
  cancellationReason: string | null;
  createdAtUtc: string;
  reservationExpiresAtUtc: string;
  items: OrderItemDto[];
  version?: string;
}

export interface PagedOrdersResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: OrderDto[];
}

export interface CreateStoreCommand {
  name: string;
  slug: string;
  storeType: StoreType;
  currencyCode: string;
  timeZoneId: string;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
}

export interface PlatformStoreDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  createdAtUtc: string;
}

export interface MerchantCategoryDto {
  id: string;
  storeId: string;
  name: string;
  slug: string;
  sortOrder: number;
  isActive: boolean;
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
}

export interface MerchantPagedProductsDto {
  items: MerchantProductDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface MerchantDeliveryZoneDto {
  id: string;
  storeId: string;
  name: string;
  flatFee: number;
  isActive: boolean;
}
