import type { DeliveryFailureReasonCode, FulfillmentMode, FulfillmentStatus, OrderStatus, PaymentStatus, ReturnDisposition } from '../common';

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

export interface AdvanceFulfillmentCommand {
  nextStatus: FulfillmentStatus;
  failureReasonCode?: DeliveryFailureReasonCode | null;
  failureNote?: string | null;
}

export interface MerchantSavedOrderViewDefinitionDto {
  version: number;
  orderStatus?: OrderStatus | null;
  fulfillmentStatus?: FulfillmentStatus | null;
  paymentStatus?: PaymentStatus | null;
  fulfillmentMode?: FulfillmentMode | null;
  hasPendingDisposition?: boolean | null;
  fromDate?: string | null;
  toDate?: string | null;
  sortBy: 'createdAt' | 'orderNumber' | 'total' | 'orderStatus' | 'fulfillmentStatus' | 'paymentStatus';
  sortDir: 'asc' | 'desc';
}

export interface MerchantSavedOrderViewDto {
  id: string;
  name: string;
  definition: MerchantSavedOrderViewDefinitionDto;
  definitionVersion: number;
  isDefault: boolean;
  createdUtc: string;
  updatedUtc: string;
  version: string;
}

export interface CreateSavedOrderViewCommand {
  name: string;
  definition: MerchantSavedOrderViewDefinitionDto;
  isDefault?: boolean;
}

export interface UpdateSavedOrderViewCommand {
  name?: string;
  definition?: MerchantSavedOrderViewDefinitionDto;
}
