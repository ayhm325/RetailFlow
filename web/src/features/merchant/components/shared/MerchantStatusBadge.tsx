import {
  FulfillmentAttemptStatus,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
} from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { useAppPreferences } from '@/lib/app-preferences';
import {
  getAttemptStatusPresentation,
  getFulfillmentStatusPresentation,
  getInventoryAvailabilityPresentation,
  getItemReservationStatusPresentation,
  getOrderReservationSummaryPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
  type StatusPresentation,
} from '../merchant-labels';
import { getProductStatusPresentation } from '../../view-models/merchant-status.view-model';

export type MerchantStatusBadgeProps = (
  | { domain: 'order'; state: OrderStatus }
  | { domain: 'fulfillment'; state: FulfillmentStatus }
  | { domain: 'payment'; state: PaymentStatus }
  | { domain: 'product'; state: ProductStatus }
  | { domain: 'inventory'; availableQuantity: number }
  | { domain: 'reservation'; state: OrderReservationSummary }
  | { domain: 'itemReservation'; state: InventoryReservationStatus }
  | { domain: 'attempt'; state: FulfillmentAttemptStatus }
) & {
  showIcon?: boolean;
  isAr?: boolean;
  className?: string;
};

function resolveStatusPresentation(props: MerchantStatusBadgeProps, isAr: boolean): StatusPresentation {
  switch (props.domain) {
    case 'order':
      return getOrderStatusPresentation(props.state, isAr);
    case 'fulfillment':
      return getFulfillmentStatusPresentation(props.state, isAr);
    case 'payment':
      return getPaymentStatusPresentation(props.state, isAr);
    case 'product':
      return getProductStatusPresentation(props.state, isAr);
    case 'inventory':
      return getInventoryAvailabilityPresentation(props.availableQuantity, isAr);
    case 'reservation':
      return getOrderReservationSummaryPresentation(props.state, isAr);
    case 'itemReservation':
      return getItemReservationStatusPresentation(props.state, isAr);
    case 'attempt':
      return getAttemptStatusPresentation(props.state, isAr);
  }
}

/**
 * Domain-typed status badge consuming the canonical WP-MER-02 semantic mapping.
 * Always renders localized text (never relies on color alone) and pairs an icon by default.
 */
export function MerchantStatusBadge(props: MerchantStatusBadgeProps) {
  const { isAr: prefIsAr } = useAppPreferences();
  const isAr = props.isAr ?? prefIsAr;
  const showIcon = props.showIcon ?? true;
  const presentation = resolveStatusPresentation(props, isAr);
  const Icon = presentation.icon;

  return (
    <Badge
      variant={presentation.variant}
      data-status-domain={props.domain}
      className={props.className}
    >
      {showIcon && <Icon aria-hidden="true" />}
      <span>{presentation.label}</span>
    </Badge>
  );
}
