import http from 'k6/http';
import { check, sleep } from 'k6';

// RetailFlow Baseline Load & Rate-Limit Verification Script (GAP-018)
// Usage: k6 run -e BASE_URL=https://localhost:5001 -e STORE_SLUG=nexacore scripts/load-tests/retailflow-load-test.js

const BASE_URL = __ENV.BASE_URL || 'https://localhost:5001';
const STORE_SLUG = __ENV.STORE_SLUG || 'nexacore';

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
  const liveRes = http.get(`${BASE_URL}/health/live`);
  check(liveRes, {
    'health/live status is 200': (r) => r.status === 200,
  });

  const catalogRes = http.get(`${BASE_URL}/api/stores/${STORE_SLUG}/catalog/products?page=1&pageSize=12`);
  check(catalogRes, {
    'catalog status is 200': (r) => r.status === 200,
  });

  sleep(0.5);
}
