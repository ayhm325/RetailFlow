import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  CreateDeliveryZoneCommand,
  MerchantDeliveryZoneDto,
  MerchantInventoryPolicyDto,
  MerchantStoreSettingsDto,
  UpdateDeliveryZoneCommand,
  UpdateFulfillmentOptionsCommand,
  UpdateStoreAddressesCommand,
  UpdateStoreBadgePolicyCommand,
  UpdateStoreBrandingCommand,
  UpdateStoreInventoryPolicyCommand,
} from '../../contracts';

export const merchantSettingsApi = {
  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantDeliveryZoneDto[]>(`/api/stores/${enc(slug)}/merchant/delivery-zones`, { signal }),

  getDeliveryZoneById: (slug: string, zoneId: string, signal?: AbortSignal) =>
    apiRequest<MerchantDeliveryZoneDto>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      { signal }
    ),

  createDeliveryZone: (slug: string, payload: CreateDeliveryZoneCommand) =>
    apiRequest<MerchantDeliveryZoneDto>(`/api/stores/${enc(slug)}/merchant/delivery-zones`, {
      method: 'POST',
      body: payload,
    }),

  updateDeliveryZone: (
    slug: string,
    zoneId: string,
    payload: UpdateDeliveryZoneCommand,
    version?: string
  ) =>
    apiRequest<MerchantDeliveryZoneDto>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  deleteDeliveryZone: (slug: string, zoneId: string, version?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      {
        method: 'DELETE',
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  getSettings: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/settings`, { signal }),

  updateBranding: (slug: string, payload: UpdateStoreBrandingCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/branding`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateAddresses: (slug: string, payload: UpdateStoreAddressesCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/addresses`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateFulfillmentOptions: (
    slug: string,
    payload: UpdateFulfillmentOptionsCommand,
    version?: string
  ) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/fulfillment-options`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateBadgePolicy: (slug: string, payload: UpdateStoreBadgePolicyCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/badge-policy`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getInventoryPolicy: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantInventoryPolicyDto>(`/api/stores/${enc(slug)}/merchant/inventory-policy`, {
      signal,
    }),
  updateInventoryPolicy: (
    slug: string,
    payload: UpdateStoreInventoryPolicyCommand,
    version?: string
  ) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/inventory-policy`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),
};
