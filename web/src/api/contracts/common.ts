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

export type CatalogSort = 'newest' | 'popular' | 'discount' | 'price_asc' | 'price_desc' | 'name_asc' | 'name_desc' | 'random';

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
