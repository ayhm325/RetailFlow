import type {
  MerchantOrderSortDirection,
  MerchantOrderSortField,
} from '@/api/endpoints/merchant.api';
import {
  FulfillmentMode,
  FulfillmentStatus,
  InventoryAdjustmentOperationType,
  MerchantProductAvailabilityFilter,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
} from '@/api/contracts';

const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const DATE_REGEX = /^\d{4}-\d{2}-\d{2}$/;

const VALID_ORDER_STATUSES = new Set<string>([
  String(OrderStatus.Pending),
  String(OrderStatus.Confirmed),
  String(OrderStatus.Cancelled),
  String(OrderStatus.Completed),
  String(OrderStatus.Rejected),
]);

const VALID_FULFILLMENT_STATUSES = new Set<string>([
  String(FulfillmentStatus.Unfulfilled),
  String(FulfillmentStatus.Preparing),
  String(FulfillmentStatus.OutForDelivery),
  String(FulfillmentStatus.Delivered),
  String(FulfillmentStatus.ReadyForPickup),
  String(FulfillmentStatus.PickedUp),
  String(FulfillmentStatus.Failed),
  String(FulfillmentStatus.Cancelled),
]);

const VALID_FULFILLMENT_MODES = new Set<string>([
  String(FulfillmentMode.Delivery),
  String(FulfillmentMode.Pickup),
]);

const VALID_PAYMENT_STATUSES = new Set<string>([
  String(PaymentStatus.Pending),
  String(PaymentStatus.Collected),
  String(PaymentStatus.Voided),
]);

const VALID_PRODUCT_STATUSES = new Set<string>([
  String(ProductStatus.Draft),
  String(ProductStatus.Published),
  String(ProductStatus.Archived),
]);

const VALID_AVAILABILITY_STATUSES = new Set<string>([
  String(MerchantProductAvailabilityFilter.InStock),
  String(MerchantProductAvailabilityFilter.OutOfStock),
  String(MerchantProductAvailabilityFilter.LowStock),
]);

const VALID_MOVEMENT_OPERATIONS = new Set<string>([
  String(InventoryAdjustmentOperationType.WriteOffDamaged),
  String(InventoryAdjustmentOperationType.WriteOffLost),
  String(InventoryAdjustmentOperationType.InitialStock),
  String(InventoryAdjustmentOperationType.ManualIncrease),
  String(InventoryAdjustmentOperationType.ManualDecrease),
  String(InventoryAdjustmentOperationType.OrderCommitted),
]);

export type TriStateFilter = 'all' | 'true' | 'false';

const VALID_ORDER_SORT_FIELDS = new Set<MerchantOrderSortField>([
  'createdAt',
  'orderNumber',
  'total',
  'orderStatus',
  'fulfillmentStatus',
  'paymentStatus',
]);

export interface MerchantOrdersFilterState {
  q: string;
  orderStatus: string;
  fulfillmentStatus: string;
  fulfillmentMode: string;
  paymentStatus: string;
  hasPendingDisposition: TriStateFilter;
  fromDate: string;
  toDate: string;
  sortBy: MerchantOrderSortField;
  sortDir: MerchantOrderSortDirection;
  page: number;
}

export interface MerchantProductsFilterState {
  q: string;
  status: string;
  availabilityStatus: string;
  categoryId: string;
  brandId: string;
  hasReservations: TriStateFilter;
  page: number;
}

export interface MerchantInventoryMovementsFilterState {
  q: string;
  productId: string;
  operationType: string;
  fromDate: string;
  toDate: string;
  page: number;
}

function parseEnumParam(value: string | null, allowed: Set<string>): string {
  if (!value) return 'all';
  const trimmed = value.trim();
  return allowed.has(trimmed) ? trimmed : 'all';
}

function parseUuidParam(value: string | null): string {
  if (!value) return 'all';
  const trimmed = value.trim();
  return UUID_REGEX.test(trimmed) ? trimmed : 'all';
}

function parseTriStateParam(value: string | null): TriStateFilter {
  if (value === 'true') return 'true';
  if (value === 'false') return 'false';
  return 'all';
}

function parsePageParam(value: string | null): number {
  if (!value) return 1;
  const parsed = Number.parseInt(value, 10);
  return Number.isInteger(parsed) && parsed >= 1 ? parsed : 1;
}

export function isValidLocalDateString(value: string): boolean {
  if (!DATE_REGEX.test(value)) return false;
  const [y, m, d] = value.split('-').map(Number);
  const dt = new Date(Date.UTC(y, m - 1, d));
  return dt.getUTCFullYear() === y && dt.getUTCMonth() === m - 1 && dt.getUTCDate() === d;
}

function parseDateParam(value: string | null): string {
  if (!value) return '';
  const trimmed = value.trim();
  if (isValidLocalDateString(trimmed)) return trimmed;
  // Also accept ISO UTC date prefix if deep-linked with YYYY-MM-DDTHH:mm:ssZ
  if (trimmed.length >= 10 && isValidLocalDateString(trimmed.slice(0, 10))) {
    return trimmed.slice(0, 10);
  }
  return '';
}

function parseOrderSortField(value: string | null): MerchantOrderSortField {
  if (!value) return 'createdAt';
  const trimmed = value.trim() as MerchantOrderSortField;
  return VALID_ORDER_SORT_FIELDS.has(trimmed) ? trimmed : 'createdAt';
}

function parseOrderSortDir(value: string | null): MerchantOrderSortDirection {
  if (!value) return 'desc';
  const normalized = value.trim().toLowerCase();
  return normalized === 'asc' ? 'asc' : 'desc';
}

export function parseOrdersSearchParams(search: string, fallbackQuery = ''): MerchantOrdersFilterState {
  const params = new URLSearchParams(search);
  let fromDate = parseDateParam(params.get('fromDate') ?? params.get('fromUtc'));
  let toDate = parseDateParam(params.get('toDate') ?? params.get('toUtc'));
  if (fromDate && toDate && fromDate > toDate) {
    fromDate = '';
    toDate = '';
  }
  return {
    // Orders search (`q`) may contain customer PII and must remain transient in memory, never persisted in URL.
    q: fallbackQuery.trim().slice(0, 64),
    orderStatus: parseEnumParam(params.get('orderStatus'), VALID_ORDER_STATUSES),
    fulfillmentStatus: parseEnumParam(params.get('fulfillmentStatus'), VALID_FULFILLMENT_STATUSES),
    fulfillmentMode: parseEnumParam(params.get('fulfillmentMode'), VALID_FULFILLMENT_MODES),
    paymentStatus: parseEnumParam(params.get('paymentStatus'), VALID_PAYMENT_STATUSES),
    hasPendingDisposition: parseTriStateParam(params.get('hasPendingDisposition')),
    fromDate,
    toDate,
    sortBy: parseOrderSortField(params.get('sortBy')),
    sortDir: parseOrderSortDir(params.get('sortDir')),
    page: parsePageParam(params.get('page')),
  };
}

export function serializeOrdersSearchParams(state: MerchantOrdersFilterState): string {
  const params = new URLSearchParams();
  // Never serialize transient order search query (`q`) into the URL/history (WP08-001 / ORD-006).
  if (state.orderStatus !== 'all') params.set('orderStatus', state.orderStatus);
  if (state.fulfillmentStatus !== 'all') params.set('fulfillmentStatus', state.fulfillmentStatus);
  if (state.fulfillmentMode !== 'all') params.set('fulfillmentMode', state.fulfillmentMode);
  if (state.paymentStatus !== 'all') params.set('paymentStatus', state.paymentStatus);
  if (state.hasPendingDisposition !== 'all') params.set('hasPendingDisposition', state.hasPendingDisposition);
  if (state.fromDate && isValidLocalDateString(state.fromDate)) params.set('fromDate', state.fromDate);
  if (state.toDate && isValidLocalDateString(state.toDate)) params.set('toDate', state.toDate);
  if (state.sortBy !== 'createdAt') params.set('sortBy', state.sortBy);
  if (state.sortDir !== 'desc') params.set('sortDir', state.sortDir);
  if (state.page > 1) params.set('page', String(state.page));
  const str = params.toString();
  return str ? `?${str}` : '';
}

export function parseProductsSearchParams(search: string, fallbackQuery = ''): MerchantProductsFilterState {
  const params = new URLSearchParams(search);
  return {
    q: (params.get('q') ?? fallbackQuery).trim().slice(0, 100),
    status: parseEnumParam(params.get('status'), VALID_PRODUCT_STATUSES),
    availabilityStatus: parseEnumParam(params.get('availabilityStatus'), VALID_AVAILABILITY_STATUSES),
    categoryId: parseUuidParam(params.get('categoryId')),
    brandId: parseUuidParam(params.get('brandId')),
    hasReservations: parseTriStateParam(params.get('hasReservations')),
    page: parsePageParam(params.get('page')),
  };
}

export function serializeProductsSearchParams(state: MerchantProductsFilterState): string {
  const params = new URLSearchParams();
  const q = state.q.trim();
  if (q) params.set('q', q);
  if (state.status !== 'all') params.set('status', state.status);
  if (state.availabilityStatus !== 'all') params.set('availabilityStatus', state.availabilityStatus);
  if (state.categoryId !== 'all') params.set('categoryId', state.categoryId);
  if (state.brandId !== 'all') params.set('brandId', state.brandId);
  if (state.hasReservations !== 'all') params.set('hasReservations', state.hasReservations);
  if (state.page > 1) params.set('page', String(state.page));
  const str = params.toString();
  return str ? `?${str}` : '';
}

export function parseInventoryMovementsSearchParams(
  search: string
): MerchantInventoryMovementsFilterState {
  const params = new URLSearchParams(search);
  let fromDate = parseDateParam(params.get('fromDate') ?? params.get('fromUtc'));
  let toDate = parseDateParam(params.get('toDate') ?? params.get('toUtc'));
  if (fromDate && toDate && fromDate > toDate) {
    fromDate = '';
    toDate = '';
  }
  return {
    q: (params.get('q') ?? '').trim().slice(0, 100),
    productId: parseUuidParam(params.get('productId')),
    operationType: parseEnumParam(params.get('operationType'), VALID_MOVEMENT_OPERATIONS),
    fromDate,
    toDate,
    page: parsePageParam(params.get('page')),
  };
}

export function serializeInventoryMovementsSearchParams(
  state: MerchantInventoryMovementsFilterState
): string {
  const params = new URLSearchParams();
  const q = state.q.trim();
  if (q) params.set('q', q);
  if (state.productId !== 'all') params.set('productId', state.productId);
  if (state.operationType !== 'all') params.set('operationType', state.operationType);
  if (state.fromDate && isValidLocalDateString(state.fromDate)) params.set('fromDate', state.fromDate);
  if (state.toDate && isValidLocalDateString(state.toDate)) params.set('toDate', state.toDate);
  if (state.page > 1) params.set('page', String(state.page));
  const str = params.toString();
  return str ? `?${str}` : '';
}

export function syncUrlSearchParams(nextSearch: string, replace = false): void {
  if (typeof window === 'undefined') return;
  const current = window.location.search || '';
  if (current === nextSearch) return;
  const hash = window.location.hash || '';
  const nextUrl = `${window.location.pathname}${nextSearch}${hash}`;
  if (replace) {
    window.history.replaceState(window.history.state, '', nextUrl);
  } else {
    window.history.pushState(null, '', nextUrl);
  }
}

function getTimeZoneOffsetMs(utcDate: Date, timeZoneId: string): number {
  const formatter = new Intl.DateTimeFormat('en-US', {
    timeZone: timeZoneId,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: false,
  });
  const parts = formatter.formatToParts(utcDate);
  const map: Record<string, number> = {};
  for (const part of parts) {
    if (part.type !== 'literal') {
      map[part.type] = Number(part.value);
    }
  }
  const hour = map.hour === 24 ? 0 : map.hour;
  const asUtc = Date.UTC(map.year, map.month - 1, map.day, hour, map.minute, map.second);
  return asUtc - utcDate.getTime();
}

export function storeLocalDateStartToUtcIso(localDate: string, timeZoneId = 'UTC'): string | undefined {
  if (!isValidLocalDateString(localDate)) return undefined;
  const [y, m, d] = localDate.split('-').map(Number);
  const guessUtcMs = Date.UTC(y, m - 1, d, 0, 0, 0);
  try {
    const offset1 = getTimeZoneOffsetMs(new Date(guessUtcMs), timeZoneId);
    const candidate1 = guessUtcMs - offset1;
    const offset2 = getTimeZoneOffsetMs(new Date(candidate1), timeZoneId);
    return new Date(guessUtcMs - offset2).toISOString();
  } catch {
    return new Date(guessUtcMs).toISOString();
  }
}

export function addDaysToLocalDate(localDate: string, days: number): string {
  const [y, m, d] = localDate.split('-').map(Number);
  const dt = new Date(Date.UTC(y, m - 1, d + days));
  const yy = dt.getUTCFullYear();
  const mm = String(dt.getUTCMonth() + 1).padStart(2, '0');
  const dd = String(dt.getUTCDate()).padStart(2, '0');
  return `${yy}-${mm}-${dd}`;
}

export function localDateRangeToUtcParams(
  fromDate: string,
  toDate: string,
  timeZoneId = 'UTC'
): { fromUtc?: string; toUtc?: string } {
  const validFrom = isValidLocalDateString(fromDate) ? fromDate : '';
  const validTo = isValidLocalDateString(toDate) ? toDate : '';
  if (validFrom && validTo && validFrom > validTo) {
    return {};
  }
  return {
    fromUtc: validFrom ? storeLocalDateStartToUtcIso(validFrom, timeZoneId) : undefined,
    // Backend uses CreatedAtUtc < ToUtc (exclusive), so add 1 store-local day to toDate.
    toUtc: validTo ? storeLocalDateStartToUtcIso(addDaysToLocalDate(validTo, 1), timeZoneId) : undefined,
  };
}
