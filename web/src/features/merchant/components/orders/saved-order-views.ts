import type {
  FulfillmentMode,
  FulfillmentStatus,
  MerchantSavedOrderViewDefinitionDto,
  OrderStatus,
  PaymentStatus,
} from '@/api/contracts';
import type { MerchantOrdersFilterState } from '../merchant-filters';

const VALID_SORT_FIELDS = new Set<MerchantSavedOrderViewDefinitionDto['sortBy']>([
  'createdAt',
  'orderNumber',
  'total',
  'orderStatus',
  'fulfillmentStatus',
  'paymentStatus',
]);

export function filterStateToSavedDefinition(
  state: MerchantOrdersFilterState
): MerchantSavedOrderViewDefinitionDto {
  // Never persist transient `q` (customer search PII), `page`, or selected IDs.
  return {
    version: 1,
    orderStatus: state.orderStatus !== 'all' ? (Number(state.orderStatus) as OrderStatus) : null,
    fulfillmentStatus:
      state.fulfillmentStatus !== 'all' ? (Number(state.fulfillmentStatus) as FulfillmentStatus) : null,
    paymentStatus: state.paymentStatus !== 'all' ? (Number(state.paymentStatus) as PaymentStatus) : null,
    fulfillmentMode:
      state.fulfillmentMode !== 'all' ? (Number(state.fulfillmentMode) as FulfillmentMode) : null,
    hasPendingDisposition:
      state.hasPendingDisposition === 'all' ? null : state.hasPendingDisposition === 'true',
    fromDate: state.fromDate || null,
    toDate: state.toDate || null,
    sortBy: state.sortBy,
    sortDir: state.sortDir,
  };
}

export function savedDefinitionToFilterPatch(
  def: MerchantSavedOrderViewDefinitionDto | null | undefined
): Omit<MerchantOrdersFilterState, 'q' | 'page'> {
  const safeSortBy = def?.sortBy && VALID_SORT_FIELDS.has(def.sortBy) ? def.sortBy : 'createdAt';
  const safeSortDir = def?.sortDir === 'asc' ? 'asc' : 'desc';
  return {
    orderStatus: typeof def?.orderStatus === 'number' ? String(def.orderStatus) : 'all',
    fulfillmentStatus:
      typeof def?.fulfillmentStatus === 'number' ? String(def.fulfillmentStatus) : 'all',
    paymentStatus: typeof def?.paymentStatus === 'number' ? String(def.paymentStatus) : 'all',
    fulfillmentMode: typeof def?.fulfillmentMode === 'number' ? String(def.fulfillmentMode) : 'all',
    hasPendingDisposition:
      def?.hasPendingDisposition === true
        ? 'true'
        : def?.hasPendingDisposition === false
          ? 'false'
          : 'all',
    fromDate: typeof def?.fromDate === 'string' ? def.fromDate : '',
    toDate: typeof def?.toDate === 'string' ? def.toDate : '',
    sortBy: safeSortBy,
    sortDir: safeSortDir,
  };
}
