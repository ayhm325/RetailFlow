import { describe, expect, it } from 'vitest';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
} from '@/api/contracts';
import { canCollectCodPayment, canMarkDeliveryFailed, getNextPrimaryFulfillmentStep } from './merchant-order-rules';

function makeOrder(overrides: Partial<OrderDto> = {}): OrderDto {
  return {
    id: 'order-1',
    storeId: 'store-1',
    customerId: 'customer-1',
    orderNumber: 'ORD-1',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Confirmed,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 10,
    deliveryFee: 2,
    total: 12,
    deliveryZoneId: null,
    deliveryZoneName: null,
    deliveryAddress: null,
    cancellationReason: null,
    createdAtUtc: '2026-12-12T00:00:00Z',
    reservationExpiresAtUtc: '2026-12-12T01:00:00Z',
    items: [],
    reservationSummary: 1,
    version: 'v1',
    fulfillmentAttempts: [],
    ...overrides,
  } as OrderDto;
}

describe('merchant order action rules', () => {
  it('starts preparing only for confirmed unfulfilled orders', () => {
    expect(getNextPrimaryFulfillmentStep(makeOrder(), false)).toEqual({
      nextStatus: FulfillmentStatus.Preparing,
      label: 'Start Preparing',
    });
    expect(getNextPrimaryFulfillmentStep(makeOrder({ orderStatus: OrderStatus.Pending }), false)).toBeNull();
  });

  it('enforces the three-attempt delivery boundary', () => {
    const attempts = [1, 2, 3].map(attemptNumber => ({ attemptNumber } as never));
    expect(getNextPrimaryFulfillmentStep(makeOrder({
      fulfillmentStatus: FulfillmentStatus.Preparing,
      fulfillmentAttempts: attempts,
    }), false)).toBeNull();
  });

  it('uses the pickup-specific fulfillment path', () => {
    expect(getNextPrimaryFulfillmentStep(makeOrder({
      fulfillmentMode: FulfillmentMode.Pickup,
      fulfillmentStatus: FulfillmentStatus.Preparing,
    }), false)?.nextStatus).toBe(FulfillmentStatus.ReadyForPickup);
  });

  it('allows COD collection only after delivery or pickup is complete', () => {
    expect(canCollectCodPayment(makeOrder({ fulfillmentStatus: FulfillmentStatus.Delivered }))).toBe(true);
    expect(canCollectCodPayment(makeOrder({ fulfillmentStatus: FulfillmentStatus.Preparing }))).toBe(false);
  });

  it('only permits marking an active delivery as failed', () => {
    expect(canMarkDeliveryFailed(makeOrder({ fulfillmentStatus: FulfillmentStatus.OutForDelivery }))).toBe(true);
    expect(canMarkDeliveryFailed(makeOrder({ fulfillmentMode: FulfillmentMode.Pickup }))).toBe(false);
  });
});
