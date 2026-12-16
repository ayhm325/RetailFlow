# WP-MD-04 — Customers Directory & Customer Management

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Implementation Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*

---

## 1. Customer Domain Model Investigation
- **No Dedicated Customer Entity:** RetailFlow does not have a `Customer` table. Customers are represented by store-scoped ASP.NET Core Identity users (`RetailFlowIdentityUser` in `AspNetUsers`, `StoreId == storeId`) assigned `RetailFlowIdentityRole.CustomerRoleId`.
- **No Guest Checkout:** `CustomerOrderEndpoints.cs` (`/cart`, `/checkout`, `/orders`) requires `.RequireAuthorization("Customer")` + `StoreResolutionEndpointFilter` + `TenantClaimMatchEndpointFilter`. Every order has a required `CustomerId` (`Guid`).
- **Identity & Deduplication:** No unsafe phone/name/email merging is performed; each registered customer user (`Id`) is the authoritative store-scoped identity.
- **Customer Count (`GET /customers/count`) Consistency:** `MerchantStoreService.GetRegisteredCustomerCountAsync` counts `AspNetUsers` (`StoreId == storeId`) joined with `CustomerRoleId`. The Customers Directory uses the exact same population, so `TotalCount` on unfiltered `/customers` equals `registeredCustomers`.

---

## 2. Backend APIs & Privacy Design
- **Endpoints (`MerchantEndpoints.cs`):**
  - `GET /api/stores/{slug}/merchant/customers` (`hasOrders`, `isActive`, `page`, `pageSize` `1..50`)
  - `POST /api/stores/{slug}/merchant/customers/search` (`MerchantCustomerSearchRequest`: `query`, `hasOrders`, `isActive`, `page`, `pageSize`) — keeps email/phone/name search terms out of URLs and logs.
  - `GET /api/stores/{slug}/merchant/customers/{customerId:guid}` — store-scoped profile (`404` if missing or belongs to another store).
  - `GET /api/stores/{slug}/merchant/customers/{customerId:guid}/orders` — reuses `OrderService.GetMerchantOrdersAsync(storeId, new MerchantOrderFilter(CustomerId: customerId), ...)` after store-scoped customer verification.
- **DTO (`MerchantCustomerDto`):** Exposes only `Id`, `DisplayName`, `Email`, `PhoneNumber` (falling back to latest order `CustomerPhone`), `EmailConfirmed`, `IsActive`, `RegisteredAtUtc` (explicitly distinguished from `FirstOrderAtUtc`/`LastOrderAtUtc`), `TotalOrders`, `ConfirmedOrCompletedOrders`, `ConfirmedOrderTotal` (explicitly disclosed as Confirmed/Completed order value incl. delivery fees, not cash settled), and `CurrencyCode`. Zero auth/security fields (`PasswordHash`, `SecurityStamp`, MFA state) are exposed.
- **Database Decisions:** Zero schema migrations required; reuses `UX_AspNetUsers_StoreId_NormalizedEmail` and `IX_Orders_StoreId_CustomerId_CreatedAtUtc`.

---

## 3. Frontend Implementation
- **Route & Navigation:** `/s/{slug}/merchant/customers` (`MerchantDashboardPage.tsx`, sidebar item `Customers` / `العملاء`).
- **Component (`MerchantCustomersSection.tsx`):**
  - Read-only Registered Customers Directory + in-page Customer Profile view + paginated Customer Order History + direct `MerchantOrderDetailDialog` reuse.
  - Search uses `POST /customers/search` with transient React state so raw PII (`email`, `phone`) never enters `window.location.search`.
  - Loading skeletons, empty directory vs empty search/filter states, `SectionErrorState` with Retry, and mobile responsive cards.

---

## 4. Verification & Remaining Blockers
- **SQL Server (`MSSQLLocalDB`):** `MerchantCustomersSqlIntegrationTests`, `MerchantInventoryMovementsSqlIntegrationTests`, `MerchantFiltersSqlIntegrationTests`, and `MerchantOverview` all passed.
- **Frontend & Hygiene:** `tsc -b` passed, `eslint .` passed, `vitest run --run src/features/merchant` (`56/56` across 13 files, including `MerchantCustomersSection.test.tsx`) passed, `vite build` (`1.64s`) passed, `git diff --check` passed.
- **Remaining Blockers:** Live authenticated **Playwright E2E** across the 6 viewports remains `BLOCKED` (env vars unset / no running Product Host); `InventoryAdjustmentTests.Test4` Production-host TLS remains `BLOCKED` on LocalDB.
