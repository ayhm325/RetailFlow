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

export const InventoryReservationStatus = {
  Active: 1,
  ReturnPending: 2,
  Released: 3,
  Committed: 4,
  WrittenOff: 5,
} as const;
export type InventoryReservationStatus =
  (typeof InventoryReservationStatus)[keyof typeof InventoryReservationStatus];

export const OrderReservationSummary = {
  Active: 1,
  ReturnPending: 2,
  PartiallyResolved: 3,
  Settled: 4,
} as const;
export type OrderReservationSummary =
  (typeof OrderReservationSummary)[keyof typeof OrderReservationSummary];

export const FulfillmentAttemptStatus = {
  Prepared: 1,
  Dispatched: 2,
  Delivered: 3,
  Failed: 4,
  Abandoned: 5,
  Cancelled: 6,
} as const;
export type FulfillmentAttemptStatus =
  (typeof FulfillmentAttemptStatus)[keyof typeof FulfillmentAttemptStatus];

export const ReturnDisposition = {
  NotRequired: 0,
  Pending: 1,
  Restockable: 2,
  Damaged: 3,
  Lost: 4,
} as const;
export type ReturnDisposition = (typeof ReturnDisposition)[keyof typeof ReturnDisposition];

export const DeliveryFailureCategory = {
  Temporary: 1,
  RequiresCorrection: 2,
  NonRecoverable: 3,
} as const;
export type DeliveryFailureCategory =
  (typeof DeliveryFailureCategory)[keyof typeof DeliveryFailureCategory];

export const DeliveryFailureReasonCode = {
  CustomerUnavailable: 1,
  NoAnswer: 2,
  RescheduleRequested: 3,
  IncompleteAddress: 4,
  WrongPhoneNumber: 5,
  AccessRestricted: 6,
  CustomerRefused: 7,
  FraudSuspected: 8,
  RestrictedArea: 9,
  DamagedInTransit: 10,
  LostInTransit: 11,
  LegacyUnknown: 99,
} as const;
export type DeliveryFailureReasonCode =
  (typeof DeliveryFailureReasonCode)[keyof typeof DeliveryFailureReasonCode];

export type CatalogSort = 'newest' | 'popular' | 'discount' | 'price_asc' | 'price_desc' | 'name_asc' | 'name_desc';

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

export interface AuthMessageResponse {
  message: string;
}

export type RegisterCustomerResponse = AuthMessageResponse;

export interface ConfirmEmailCommand {
  userId: string;
  token: string;
}

export interface ResetPasswordCommand {
  email: string;
  token: string;
  newPassword: string;
}

export interface AuthenticatedUserDto {
  userId: string;
  storeId: string | null;
  email: string;
  displayName: string;
  role: AppRole;
  mfaRequiredForPlatformAccess?: boolean;
}

export type MfaChallengeType = 'enrollment' | 'verification';

export interface MfaChallengeStatusDto {
  active: boolean;
  mfaChallengeType: MfaChallengeType | null;
  expiresAtUtc: string | null;
}

export interface TwoFactorSetupDto {
  sharedKey: string;
  authenticatorUri: string;
  expiresAtUtc: string;
}

export interface MfaEnrollmentCompletionDto {
  user: AuthenticatedUserDto;
  recoveryCodes: string[];
}

export type StoreLoginResult =
  | { kind: 'authenticated'; user: AuthenticatedUserDto }
  | { kind: 'mfa-challenge'; challengeType: MfaChallengeType; expiresAtUtc: string };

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
  reservationStatus: InventoryReservationStatus;
  orderItemId: string;
}

export interface FulfillmentAttemptItemDto {
  id: string;
  orderItemId: string;
  productId: string;
  quantity: number;
  returnDisposition: ReturnDisposition;
  returnedAtUtc: string | null;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
  resolutionNote: string | null;
}

export interface FulfillmentAttemptDto {
  id: string;
  attemptNumber: number | null;
  status: FulfillmentAttemptStatus;
  isActive: boolean;
  preparedAtUtc: string;
  dispatchedAtUtc: string | null;
  deliveredAtUtc: string | null;
  failedAtUtc: string | null;
  cancelledAtUtc: string | null;
  failureReasonCode: DeliveryFailureReasonCode | null;
  failureCategory: DeliveryFailureCategory | null;
  failureNote: string | null;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
  resolutionNote: string | null;
  items: FulfillmentAttemptItemDto[];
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
  reservationSummary: OrderReservationSummary;
  version: string;
  fulfillmentAttempts: FulfillmentAttemptDto[] | null;
  customerPhone?: string | null;
}

export interface PublicOrderTrackingHistoryDto {
  fromOrderStatus: OrderStatus | null;
  toOrderStatus: OrderStatus;
  fromFulfillmentStatus: FulfillmentStatus | null;
  toFulfillmentStatus: FulfillmentStatus;
  occurredAtUtc: string;
}

export interface PublicFulfillmentAttemptTrackingDto {
  attemptNumber: number | null;
  status: FulfillmentAttemptStatus;
  preparedAtUtc: string;
  dispatchedAtUtc: string | null;
  deliveredAtUtc: string | null;
  failedAtUtc: string | null;
}

export interface PublicOrderTrackingDto {
  orderNumber: string;
  fulfillmentMode: FulfillmentMode;
  orderStatus: OrderStatus;
  fulfillmentStatus: FulfillmentStatus;
  paymentStatus: PaymentStatus;
  currencyCode: string;
  total: number;
  createdAtUtc: string;
  statusHistory: PublicOrderTrackingHistoryDto[];
  deliveryAttempts: PublicFulfillmentAttemptTrackingDto[];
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

export interface PlatformOverviewDto {
  totalStores: number;
  activeStores: number;
  pendingApprovalStores: number;
  suspendedStores: number;
  rejectedStores: number;
  totalProducts: number;
  storesWithoutActiveMerchantOwner: number;
  pendingInvitations: number;
}

export interface PlatformStoreListQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: number | null;
  storeType?: StoreType | null;
  sort?: 'created_desc' | 'created_asc' | 'name_asc' | 'name_desc' | 'status_asc';
}

export interface PlatformStoreListItemDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  productCount: number;
  categoryCount: number;
  primaryMerchantEmail?: string | null;
  activeMerchantCount: number;
  pendingInvitationCount: number;
  createdAtUtc: string;
}

export interface PagedPlatformStoresDto {
  items: PlatformStoreListItemDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface PlatformMerchantAccountDto {
  userId: string;
  displayName: string;
  email: string;
  role: string;
  isActive: boolean;
  emailConfirmed: boolean;
  mfaEnrollmentStatus: string;
  createdAtUtc: string;
}

export interface PlatformMerchantInvitationDto {
  id: string;
  storeId: string;
  intendedEmail: string;
  role: string;
  status: 'Pending' | 'Accepted' | 'Expired' | 'Revoked' | string;
  invitedByUserId: string;
  createdAtUtc: string;
  expiresAtUtc: string;
  acceptedAtUtc?: string | null;
  revokedAtUtc?: string | null;
}

export interface PlatformStoreDetailsDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  timeZoneId: string;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
  logoUrl?: string | null;
  primaryColor?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
  categoryCount: number;
  productCount: number;
  createdAtUtc: string;
  merchants: PlatformMerchantAccountDto[];
  invitations: PlatformMerchantInvitationDto[];
}

export interface CreateMerchantInvitationCommand {
  email: string;
}

export interface UpdatePlatformStoreCommand {
  storeType: StoreType;
  deliveryEnabled?: boolean;
  pickupEnabled?: boolean;
}

export interface AcceptMerchantInvitationCommand {
  token: string;
  displayName: string;
  password: string;
}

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
}

export interface MerchantPagedProductsDto {
  items: MerchantProductDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface CreateDeliveryZoneCommand {
  name: string;
  flatFee: number;
  isEnabled?: boolean;
}

export interface UpdateDeliveryZoneCommand {
  flatFee: number;
  isEnabled: boolean;
  name?: string | null;
}

export interface UpdateStoreBrandingCommand {
  name: string;
  logoUrl?: string | null;
  primaryColor?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
}

export interface UpdateStoreAddressesCommand {
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
}

export interface UpdateFulfillmentOptionsCommand {
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
}

export interface UpdateStoreBadgePolicyCommand {
  newProductBadgeDays: number;
  minDiscountBadgePercent: number;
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

export interface UpdateDeliveryDestinationCommand {
  deliveryZoneId: string;
  deliveryAddress: string;
}

export interface OrderItemDispositionRequest {
  orderItemId: string;
  disposition: ReturnDisposition;
  note?: string | null;
}

export interface ResolveInventoryDispositionRequest {
  fulfillmentAttemptId: string;
  items: OrderItemDispositionRequest[];
}

export interface MerchantDeliveryZoneDto {
  id: string;
  storeId: string;
  name: string;
  flatFee: number;
  isEnabled: boolean;
  createdAtUtc: string;
  version: string;
}

export interface AdvanceFulfillmentCommand {
  nextStatus: FulfillmentStatus;
  failureReasonCode?: DeliveryFailureReasonCode | null;
  failureNote?: string | null;
}
