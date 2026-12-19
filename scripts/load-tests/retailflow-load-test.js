import http from 'k6/http';
import { check } from 'k6';

// RetailFlow storefront bootstrap and public catalog baseline (GAP-018).
// The storefront scenario mirrors the public reads performed when NexaCore loads:
// store identity, categories, brands, discounted products, and the main product rail.
//
// Usage:
//   k6 run -e BASE_URL=https://localhost:5001 -e STORE_SLUG=nexacore scripts/load-tests/retailflow-load-test.js
//
// Optional:
//   -e PAGE_LOADS_PER_MINUTE=10 (default; 5 requests per page load = 50 requests/minute)
//   -e DURATION=3m
//   -e PRODUCT_ID=<published-product-guid> to include a product detail read.
//
// Keep the default request rate below the configured per-IP public catalog budget.
// Increase PAGE_LOADS_PER_MINUTE deliberately when running a controlled rate-limit
// exercise; a failed 429 threshold is then an expected signal, not a performance pass.

const BASE_URL = __ENV.BASE_URL || 'https://localhost:5001';
const STORE_SLUG = __ENV.STORE_SLUG || 'nexacore';
const PRODUCT_ID = __ENV.PRODUCT_ID || '';
const PAGE_LOADS_PER_MINUTE = Number(__ENV.PAGE_LOADS_PER_MINUTE || 10);
const DURATION = __ENV.DURATION || '3m';

if (!Number.isInteger(PAGE_LOADS_PER_MINUTE) || PAGE_LOADS_PER_MINUTE < 1) {
  throw new Error('PAGE_LOADS_PER_MINUTE must be a positive integer.');
}

const STORE_API = `${BASE_URL}/api/stores/${encodeURIComponent(STORE_SLUG)}`;

export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    storefront_homepage: {
      executor: 'constant-arrival-rate',
      rate: PAGE_LOADS_PER_MINUTE,
      timeUnit: '1m',
      duration: DURATION,
      preAllocatedVUs: Math.max(2, Math.ceil(PAGE_LOADS_PER_MINUTE / 5)),
      maxVUs: Math.max(10, PAGE_LOADS_PER_MINUTE),
    },
  },
  thresholds: {
    http_req_duration: ['p(95)<500'],
    http_req_failed: ['rate<0.01'],
  },
};

export default function () {
  const seed = __ITER + 1;
  const requests = [
    ['GET', STORE_API, null, { tags: { name: 'store.identity', group: 'storefront-homepage' } }],
    ['GET', `${STORE_API}/catalog/categories`, null, { tags: { name: 'catalog.categories', group: 'storefront-homepage' } }],
    ['GET', `${STORE_API}/catalog/brands`, null, { tags: { name: 'catalog.brands', group: 'storefront-homepage' } }],
    ['GET', `${STORE_API}/catalog/products?page=1&pageSize=10&onSale=true&sort=discount`, null, {
      tags: { name: 'catalog.deals', group: 'storefront-homepage' },
    }],
    ['GET', `${STORE_API}/catalog/products?page=1&pageSize=15&sort=random&seed=${seed}`, null, {
      tags: { name: 'catalog.products', group: 'storefront-homepage' },
    }],
  ];

  if (PRODUCT_ID) {
    requests.push([
      'GET',
      `${STORE_API}/catalog/products/${encodeURIComponent(PRODUCT_ID)}`,
      null,
      { tags: { name: 'catalog.product-detail', group: 'storefront-homepage' } },
    ]);
  }

  // Send the same independent reads concurrently, as a browser does during
  // initial page composition. This exposes request bursts and shared-IP limits.
  const responses = http.batch(requests);
  const routeNames = requests.map(request => request[3].tags.name);

  responses.forEach((response, index) => {
    const routeName = routeNames[index];
    check(response, {
      [`${routeName} status is 200`]: result => result.status === 200,
      [`${routeName} is not rate limited`]: result => result.status !== 429,
    });
  });
}
