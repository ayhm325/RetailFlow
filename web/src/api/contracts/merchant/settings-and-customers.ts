import type { StoreType } from '../common';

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

export interface UpdateStoreInventoryPolicyCommand {
  lowStockThreshold: number;
}

export interface MerchantInventoryPolicyDto {
  lowStockThreshold: number;
}

export interface MerchantCustomerDto {
  id: string;
  displayName: string;
  email: string | null;
  phoneNumber: string | null;
  emailConfirmed: boolean;
  isActive: boolean;
  registeredAtUtc: string;
  totalOrders: number;
  confirmedOrCompletedOrders: number;
  confirmedOrderTotal: number;
  currencyCode: string;
  firstOrderAtUtc: string | null;
  lastOrderAtUtc: string | null;
}

export interface MerchantPagedCustomersDto {
  items: MerchantCustomerDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface MerchantStoreSettingsDto {
  storeId: string;
  storeName: string;
  storeType: StoreType;
  logoUrl: string | null;
  primaryColor: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  publicAddress: string | null;
  fulfillmentAddress: string | null;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  newProductBadgeDays: number;
  minDiscountBadgePercent: number;
  lowStockThreshold: number;
  currencyCode: string;
  timeZoneId: string;
  storeVersion: string;
  settingsVersion: string;
}

export interface MerchantDeliveryZoneDto {
  id: string;
  storeId: string;
  name: string;
  flatFee: number;
  isEnabled: boolean;
  createdAtUtc: string;
  version: string;
  orderCount?: number;
}
