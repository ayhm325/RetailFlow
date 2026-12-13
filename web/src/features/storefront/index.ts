export { StorefrontAtmosphere } from './components/StorefrontAtmosphere';
/** Public storefront customer-state projections consumed by the app shell. */
export {
  readSavedProducts,
  useRecentProducts,
  useSavedProducts,
} from './state/saved-products';
export {
  COMPARE_PRODUCTS_UPDATED_EVENT,
  readComparedProducts,
  useCompareProducts,
} from './state/compare-products';
export type { StoreCommerceView } from './types';
