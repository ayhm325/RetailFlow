import http from 'k6/http';
import { check, sleep } from 'k6';

// RetailFlow Baseline Load & Public Catalog Coverage (GAP-018)
// Usage:
//   k6 run -e BASE_URL=https://localhost:5001 -e STORE_SLUG=nexacore scripts/load-tests/retailflow-load-test.js
// Optional:
//   -e PRODUCT_ID=<published-product-guid> to include product detail reads.

const BASE_URL = __ENV.BASE_URL || 'https://localhost:5001';
const STORE_SLUG = __ENV.STORE_SLUG || 'nexacore';
const PRODUCT_ID = __ENV.PRODUCT_ID || '';

const PUBLIC_CATALOG_ROUTES = [
  { name: 'store.identity', path: '' },
  { name: 'delivery.zones', path: '/delivery-zones' },
  { name: 'catalog.categories', path: '/catalog/categories' },
  { name: 'catalog.brands', path: '/catalog/brands' },
  { name: 'catalog.filters', path: '/catalog/filters' },
  { name: 'catalog.products', path: '/catalog/products?page=1&pageSize=12' },
  ...(PRODUCT_ID
    ? [{ name: 'catalog.product-detail', path: `/catalog/products/${encodeURIComponent(PRODUCT_ID)}` }]
    : []),
];

export const options = {
  insecureSkipTLSVerify: true,
  stages: [
    { duration: '15s', target: 10 },
    { duration: '30s', target: 25 },
    { duration: '15s', target: 0 },
  ],
  thresholds: {
    http_req_duration: ['p(95)<500'],
    http_req_failed: ['rate<0.01'],
  },
};

export default function () {
  const liveRes = http.get(`${BASE_URL}/health/live`, {
    tags: { name: 'health.live' },
  });
  check(liveRes, {
    'health/live status is 200': (r) => r.status === 200,
  });

  // Rotate one public storefront route per iteration. This preserves the original
  // two-request-per-iteration load shape while covering the public read surface.
  const route = PUBLIC_CATALOG_ROUTES[__ITER % PUBLIC_CATALOG_ROUTES.length];
  const catalogRes = http.get(
    `${BASE_URL}/api/stores/${encodeURIComponent(STORE_SLUG)}${route.path}`,
    { tags: { name: route.name } }
  );
  check(catalogRes, {
    [`${route.name} status is 200`]: (r) => r.status === 200,
  });

  sleep(0.5);
}
