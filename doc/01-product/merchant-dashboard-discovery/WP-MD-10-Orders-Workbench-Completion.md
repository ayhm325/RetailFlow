# WP-MD-10 — Orders Workbench Completeness & Technical Design

- **Work Package:** `WP-MD-10` (`P1`, Dependencies: `WP-MD-00`, `DEC-011`, `DEC-012`)
- **Date:** `2026-12-16`
- **Scope Status:**
  - `ORD-001..013`: **Implemented & Verified** (`ORD-003` & `ORD-006` runtime-verified in Playwright).
  - `ORD-014` (Server-Side Deterministic Order Sorting): **Implemented & SQL Integration Tested**.
  - `ORD-016` (Non-Mutating Bulk Selection & Batch Packing-Slip Print): **Partially Implemented** *(UI selection + batch print implemented & unit-tested; selected-order CSV export gated on `ORD-017`/`DEC-012`)*.
  - `ORD-017` (Safe Orders CSV Export): **Partially Implemented** *(OWASP `CsvExportSanitizer` hardened & unit-tested; `POST /orders/export` endpoint gated on `DEC-010`/`DEC-012` & max export size/sync-vs-async policy)*.
  - `ORD-015` (Saved Views — `DEC-011`): **Implemented** *(Option A: store-scoped, actor-owned SQL persistence + `If-Match` concurrency + frontend `MerchantSavedOrderViewsBar`; `DEC-011` remains `PENDING OWNER APPROVAL`)*.
  - `ORD-018` (Bulk State Mutations — `DEC-012` Option B): **Deferred / Owner Decision Blocked**.

---

## 1. `ORD-017` OWASP CSV Security Hardening & Remaining Policy Gates
- **Implemented (`src/RetailFlow.Application/Common/CsvExportSanitizer.cs`):**
  - Neutralizes untrusted text cells starting with `=`, `+`, `-`, `@`, `\t`, `\r`, and full-width Unicode equivalents (`\uFF1D`, `\uFF0B`, `\uFF0D`, `\uFF20`), including after leading Unicode whitespace (`char.IsWhiteSpace`).
  - Separates trusted typed numeric formatting (`FormatNumericCell(decimal, string?)` / `FormatNumericCell(long)`) so legitimate negative monetary amounts (e.g. `-15.500`) are never corrupted with a leading `'`.
  - Applies RFC 4180 double-quote escaping and UTF-8 BOM (`0xEF, 0xBB, 0xBF`) for Arabic/Unicode Excel & LibreOffice compatibility.
  - **Compatibility limitation:** Downstream raw-CSV parsers must expect the OWASP-recommended leading `'` on neutralized text cells.
- **Unresolved Policy Blockers (Why `POST /orders/export` is NOT yet exposed):**
  1. Approved export column allowlist & customer PII policy (`DEC-010` / `DEC-012`).
  2. Maximum row/byte limit and synchronous streaming vs asynchronous background export job policy.

---

## 2. `ORD-015` / `DEC-011` Saved Order Views — Implemented Architecture (`DEC-011 PENDING OWNER APPROVAL`)
- **Problem:** Merchants need reusable order filter/sort presets without leaking transient PII `q` or exposing another actor's views.
- **Implemented Architecture (Option A):** Store-scoped, actor-owned saved views persisted in SQL Server (`MerchantSavedOrderViews`: `Id`, `StoreId`, `OwnerUserId`, `Name`, `NormalizedName`, `DefinitionJson`, `DefinitionVersion`, `IsDefault`, `CreatedUtc`, `UpdatedUtc`, `RowVersion`), with unique index `UX_MerchantSavedOrderViews_StoreId_OwnerUserId_NormalizedName`, filtered unique index `UX_MerchantSavedOrderViews_StoreId_OwnerUserId_Default` (`[IsDefault] = 1`), and `MaxPerOwnerPerStore = 25`. Store-wide shared views remain deferred until `WP-SEC-01`.
- **Implemented Operations & Contract:**
  1. **List / Get (`GET /api/stores/{slug}/merchant/orders/saved-views`, `GET .../saved-views/{viewId}`):** Returns views where `StoreId == storeId && OwnerUserId == ownerUserId` (`404` on cross-actor/cross-store `viewId` lookup; `403` on store claim mismatch).
  2. **Create (`POST .../saved-views`):** Validates name (`1..80` chars), normalized uniqueness, max `25` limit, and strict `SavedOrderViewDefinitionValidator` (`JsonUnmappedMemberHandling.Disallow` rejecting `q`, `query`, `customerPhone`, `page`, `selectedOrderIds`).
  3. **Update / Rename / Set Default (`PUT .../saved-views/{viewId}`, `PUT .../saved-views/{viewId}/default` with `If-Match`):** Enforces `RowVersion` optimistic concurrency (`412` on mismatch), `StoreId` + `OwnerUserId` ownership, and transactional default switching.
  4. **Duplicate (`POST .../saved-views/{viewId}/duplicate`):** Creates a non-default copy with unique `(Copy)` / `(Copy N)` naming.
  5. **Delete (`DELETE .../saved-views/{viewId}` with `If-Match`):** Enforces ownership and `RowVersion` concurrency.
  6. **Frontend (`MerchantSavedOrderViewsBar.tsx` + `saved-order-views.ts`):** Built-in `All Orders` (`__all__`), saved views dropdown with default `★`, auto-activation of default view only when `!hasExplicitUrlParams`, Save/Rename/Duplicate/Update/Set Default/Delete modals, and safe fallback for obsolete definitions.
- **Alternatives & Implications:** Option B (Store-wide shared views before RBAC) risks unmoderated overwrites across staff; Option C (Session-only) loses presets across logins. Option A adds 1 SQL table/migration (`AddMerchantSavedOrderViews`), zero PII leakage, and strict `(StoreId, OwnerUserId)` isolation.

---

## 3. `ORD-018` Technical Design (`DEC-012` Option B — Deferred)
- **Contract (Proposed):** `POST /api/stores/{slug}/merchant/orders/bulk/confirm` (or `/fulfillment`) with `Idempotency-Key` and `Items: [{ OrderId, ExpectedVersion }]`.
- **Execution Guarantees:** Per-order `If-Match` / `RowVersion` check inside per-order transaction boundary (no all-or-nothing lock across unrelated orders), per-order outcome array (`Succeeded`, `Conflict412`, `InvalidTransition`, `NotFound`), inventory reservation invariants preserved, and per-order audit log entries (`OrderId`, `ActorId`, `StoreId`).
