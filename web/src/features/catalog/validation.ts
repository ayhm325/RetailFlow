import type { CatalogProductSummaryDto } from '@/api/contracts';

/**
 * Runtime guard shared by store-scoped catalog caches. Browser storage is an
 * untrusted persistence boundary: old app versions or manually edited values
 * must not be treated as catalog DTOs without validating their required shape.
 */
export function isCatalogProductSummary(
  value: unknown,
): value is CatalogProductSummaryDto {
  if (!value || typeof value !== 'object') return false;

  const item = value as Partial<CatalogProductSummaryDto>;
  return (
    typeof item.id === 'string' &&
    typeof item.name === 'string' &&
    typeof item.price === 'number' &&
    typeof item.currencyCode === 'string' &&
    typeof item.categoryName === 'string' &&
    typeof item.categorySlug === 'string' &&
    typeof item.isAvailable === 'boolean'
  );
}
