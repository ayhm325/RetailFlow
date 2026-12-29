import http from 'k6/http';
import { check } from 'k6';

// RetailFlow storefront bootstrap and public catalog baseline (GAP-018).
// The homepage scenario mirrors the independent storefront reads:
// identity, categories, brands, discounted products, and the main product rail.
// A second scenario exercises delivery zones and catalog facets without inflating
// the modeled homepage request count.
//
// Usage:
//   k6 run -e BASE_URL=https://localhost:5001 -e STORE_SLUG=<store-slug> scripts/load-tests/retailflow-load-test.js
//
// Optional:
//   -e PAGE_LOADS_PER_MINUTE=8 (default; 5 requests per page load)
//   -e CATALOG_READS_PER_MINUTE=12 (default; alternates filters and delivery zones)
//   -e AUTH_READS_PER_MINUTE=4 (default; used only when CUSTOMER_COOKIE/MERCHANT_COOKIE env vars are set)
//   -e INSECURE_SKIP_TLS_VERIFY=true (local self-signed certs only; default false)
//   -e DURATION=3m
//   -e PRODUCT_ID=<published-product-guid> to include product detail reads.
// Provide CUSTOMER_COOKIE / MERCHANT_COOKIE via environment/secret store, never as literal CLI arguments.
//
// Default total load is 52 public requests/minute per test IP (40 homepage + 12
// ancillary reads), below the documented 120 requests/60s default HTTP budget.
// Increase rates deliberately for a controlled capacity/rate-limit exercise.

const BASE_URL = __ENV.BASE_URL || 'https://localhost:5001';
const STORE_SLUG = (__ENV.STORE_SLUG || '').trim();
if (!STORE_SLUG) {
  throw new Error('STORE_SLUG environment variable is required (e.g. -e STORE_SLUG=<store-slug>).');
}
const PRODUCT_ID = __ENV.PRODUCT_ID || '';
const PAGE_LOADS_PER_MINUTE = Number(__ENV.PAGE_LOADS_PER_MINUTE || 8);
const CATALOG_READS_PER_MINUTE = Number(__ENV.CATALOG_READS_PER_MINUTE || 12);
const AUTH_READS_PER_MINUTE = Number(__ENV.AUTH_READS_PER_MINUTE || 4);
const CUSTOMER_COOKIE = __ENV.CUSTOMER_COOKIE || '';
const MERCHANT_COOKIE = __ENV.MERCHANT_COOKIE || '';
const DURATION = __ENV.DURATION || '3m';

for (const [name, rate] of [
  ['PAGE_LOADS_PER_MINUTE', PAGE_LOADS_PER_MINUTE],
  ['CATALOG_READS_PER_MINUTE', CATALOG_READS_PER_MINUTE],
  ['AUTH_READS_PER_MINUTE', AUTH_READS_PER_MINUTE],
]) {
  if (!Number.isInteger(rate) || rate < 1) {
    throw new Error(`${name} must be a positive integer.`);
  }
}

const STORE_API = `${BASE_URL}/api/stores/${encodeURIComponent(STORE_SLUG)}`;
const CATALOG_READ_ROUTES = [
  { name: 'delivery.zones', path: '/delivery-zones' },
  { name: 'catalog.filters', path: '/catalog/filters' },
  ...(PRODUCT_ID
    ? [{ name: 'catalog.product-detail', path: `/catalog/products/${encodeURIComponent(PRODUCT_ID)}` }]
    : []),
];

export const options = {
  insecureSkipTLSVerify: __ENV.INSECURE_SKIP_TLS_VERIFY === 'true',
  scenarios: {
    storefront_homepage: {
      executor: 'constant-arrival-rate',
      exec: 'storefrontHome',
      rate: PAGE_LOADS_PER_MINUTE,
      timeUnit: '1m',
      duration: DURATION,
      preAllocatedVUs: Math.max(2, Math.ceil(PAGE_LOADS_PER_MINUTE / 5)),
      maxVUs: Math.max(10, PAGE_LOADS_PER_MINUTE),
    },
    catalog_read_surface: {
      executor: 'constant-arrival-rate',
      exec: 'catalogReadSurface',
      rate: CATALOG_READS_PER_MINUTE,
      timeUnit: '1m',
      duration: DURATION,
      preAllocatedVUs: Math.max(2, Math.ceil(CATALOG_READS_PER_MINUTE / 5)),
      maxVUs: Math.max(10, CATALOG_READS_PER_MINUTE),
    },
    ...(CUSTOMER_COOKIE
      ? {
          authenticated_customer_reads: {
            executor: 'constant-arrival-rate',
            exec: 'customerAuthenticatedRead',
            rate: AUTH_READS_PER_MINUTE,
            timeUnit: '1m',
            duration: DURATION,
            preAllocatedVUs: 1,
            maxVUs: Math.max(4, AUTH_READS_PER_MINUTE),
          },
        }
      : {}),
    ...(MERCHANT_COOKIE
      ? {
          authenticated_merchant_reads: {
            executor: 'constant-arrival-rate',
            exec: 'merchantAuthenticatedRead',
            rate: AUTH_READS_PER_MINUTE,
            timeUnit: '1m',
            duration: DURATION,
            preAllocatedVUs: 1,
            maxVUs: Math.max(4, AUTH_READS_PER_MINUTE),
          },
        }
      : {}),
  },
  thresholds: {
    http_req_duration: ['p(95)<500'],
    http_req_failed: ['rate<0.01'],
  },
};

export function storefrontHome() {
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

  const responses = http.batch(requests);
  const routeNames = requests.map(request => request[3].tags.name);

  responses.forEach((response, index) => {
    const routeName = routeNames[index];
    check(response, {
      [`${routeName} status is 200`]: result => result.status === 200,
      [`${routeName} content-type is json`]: result => String(result.headers['Content-Type'] || '').toLowerCase().includes('json'),
      [`${routeName} is not rate limited`]: result => result.status !== 429,
    });
  });
}

export function customerAuthenticatedRead() {
  const response = http.get(`${STORE_API}/orders?page=1&pageSize=10`, {
    headers: { Cookie: CUSTOMER_COOKIE },
    tags: { name: 'customer.orders', group: 'authenticated-customer' },
  });
  check(response, {
    'customer.orders status is 200': result => result.status === 200,
    'customer.orders content-type is json': result => String(result.headers['Content-Type'] || '').toLowerCase().includes('json'),
    'customer.orders is not rate limited': result => result.status !== 429,
  });
}

export function merchantAuthenticatedRead() {
  const response = http.get(`${STORE_API}/merchant/orders?page=1&pageSize=10`, {
    headers: { Cookie: MERCHANT_COOKIE },
    tags: { name: 'merchant.orders', group: 'authenticated-merchant' },
  });
  check(response, {
    'merchant.orders status is 200': result => result.status === 200,
    'merchant.orders content-type is json': result => String(result.headers['Content-Type'] || '').toLowerCase().includes('json'),
    'merchant.orders is not rate limited': result => result.status !== 429,
  });
}

export function catalogReadSurface() {
  const route = CATALOG_READ_ROUTES[__ITER % CATALOG_READ_ROUTES.length];
  const response = http.get(`${STORE_API}${route.path}`, {
    tags: { name: route.name, group: 'catalog-read-surface' },
  });

  check(response, {
    [`${route.name} status is 200`]: result => result.status === 200,
    [`${route.name} content-type is json`]: result => String(result.headers['Content-Type'] || '').toLowerCase().includes('json'),
    [`${route.name} is not rate limited`]: result => result.status !== 429,
  });
}

export default function () {
  storefrontHome();
}
