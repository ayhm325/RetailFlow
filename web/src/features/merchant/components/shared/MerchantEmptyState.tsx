import {
  EmptyState,
  type EmptyStateProps,
} from '@/components/shared/EmptyState';

export type MerchantEmptyStateProps = Omit<EmptyStateProps, 'dataSlot'>;

/**
 * Merchant-scoped alias wrapping the shared EmptyState primitive.
 * Preserves existing exports and data-slot="merchant-empty-state" contract.
 */
export function MerchantEmptyState(props: MerchantEmptyStateProps) {
  return <EmptyState {...props} dataSlot="merchant-empty-state" />;
}
