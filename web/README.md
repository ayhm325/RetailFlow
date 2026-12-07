# RetailFlow Frontend (`web/`)

Same-origin React 19 + TypeScript + Vite + Tailwind CSS v4 + Radix UI single-page application hosted by `RetailFlow.Api` (Product Host).

## Architecture & Capabilities

- **Routing (`src/app/router.tsx`):** Portal (`/`), Storefront (`/s/{slug}`), Store Auth (`/s/{slug}/auth`), Cart & COD Checkout (`/s/{slug}/cart`), Customer Orders & Detail (`/s/{slug}/orders`, `/s/{slug}/orders/{orderId}`), Merchant Workspace (`/s/{slug}/merchant/{overview|orders|products|categories|zones|settings}`), and Platform Console (`/platform`).
- **API & Security (`src/api/client.ts`):** Central `fetch` wrapper enforcing `credentials: 'same-origin'`, `X-CSRF: 1` on unsafe methods, RFC 9457 `ProblemDetails` normalization, and per-request CSP `nonce` injection for Radix UI runtime styles (`src/main.tsx`).
- **Design System & Localization (`src/styles/tokens.css`, `src/lib/`):** Warm ivory / deep plum / burgundy / amber token system, Arabic RTL (`ar`) default & English LTR (`en`) switching persisted in `localStorage` (`retailflow.lang`), Latin digits (`0–9`), `<bdi dir="ltr">` identifier isolation, and `Currency.MinorUnit` formatting parity. See [`doc/02-architecture/Frontend-Design-System.md`](../doc/02-architecture/Frontend-Design-System.md).

## Scripts

- `npm run dev` — Start Vite dev server at `http://127.0.0.1:5173`
- `npm run typecheck` — Run strict TypeScript project-reference check (`tsc -b`)
- `npm run lint` — Run ESLint flat config (`eslint .`)
- `npm test` — Run Vitest unit & component test suite
- `npm run build` — Run `tsc -b && vite build`
- `npm run e2e` — Run Playwright + `@axe-core/playwright` E2E suite against Product Host
