# RF-STORE-OWNERSHIP-10 — RF-09 Finalization & EO-07 Merchant `If-Match` Consistency Verification

**Task ID:** `RF-STORE-OWNERSHIP-10`
**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Starting HEAD:** `e8f3d933495429478650b75c3e8b0af424dca664` *(note: RF-09 was committed & pushed by explicit user approval as `e8f3d93` immediately prior to this task)*
**Stage 1 (RF-09):** **`FINALIZATION PASS`**
**Stage 2 (RF-10 / EO-07):** **`EO-07 VERIFIED — IMPLEMENTATION COMPLETE`**
**Overall Task Status:** **`COMPLETED — BOTH STAGES VERIFIED`**
*(Local uncommitted changes for Stage 2 only. No commit, push, PR, merge, or deployment performed.)*

---

## 1. Stage 1 — RF-09 Finalization Evidence

- **Git Baseline Verified:** `feature/store-ownership-governance` @ `e8f3d933495429478650b75c3e8b0af424dca664` (ancestors: `ef69c53`, `7fb523d`, `1207ed9`). `doc/06-security/RF-STORE-OWNERSHIP-09-Independent-Verification-and-Closure.md` preserved untouched.
- **Global Deadline (Windows PowerShell 5.1):**
  - `Test-RetailFlowLoadBaseline.ps1`: **`Passed=32 Failed=0 Skipped=0`** (`exit 0`, 14s).
  - 4×10 deadline matrix (`verify-rf09-deadlines-10x.ps1`): **`40/40` (`mismatches=0/10`)**.
- **Combined Post-Fix Release SQL Regression Suite (`task-1495`):**
  - Filter: `Remediation08Tests | PlatformGovernanceIntegrityTests | PlatformAdminAndInvitationTests | AuthorizationAndTenantIsolationTests | PlatformAuditLogPermissionGateTests`
  - Command: `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --no-build`
  - Result: **`Passed! - Failed: 0, Passed: 22, Skipped: 0, Total: 22, Duration: 1 m`** (`exit 0`).
- **RF-09 D-04 Note:** Real SQL Server `AFTER INSERT` trigger rollback evidence covers `CreateStoreAsync` and `CreateMerchantOwnerAsync` (plus `ChangeTracker` detach fix on `CreateStoreAsync` and `CreateMerchantInvitationAsync`). `UpdateStoreAsync`, `CreateMerchantInvitationAsync`, `ResendMerchantInvitationAsync`, and `RevokeMerchantInvitationAsync` share the exact same scoped `RetailFlowDbContext` + `IsolationLevel.ReadCommitted` transaction pattern and are verified via `ThrowingPlatformAuditLogService` rollback tests plus full success-path SQL tests.
- **Stage 1 Gate Verdict:** **`RF-09 FINALIZATION: PASS`**.

---

## 2. Stage 2 — EO-07 Source Audit & Comparison Matrix

Every other Merchant endpoint family (`Orders`, `Orders.Delivery`, `Returns`, `StockCounts`, `SavedOrderViews`, `Finance`) and `CustomerOrderEndpoints` already checked `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(...);` immediately after `IfMatchHeaderParser.Parse(...)`.

The following **5 files (18 state-changing endpoints)** parsed `If-Match` but passed `IfMatchPrecondition.Invalid` directly into the Application/Infrastructure service without returning HTTP `400 Bad Request` (`invalid_if_match_header`) upfront:

| Endpoint Family | File | Endpoints Missing Upfront Check | Existing Parser & Helper | Required & Applied Change |
|---|---|---:|---|---|
| Settings | `MerchantEndpoints.Settings.cs` | 5 (`branding`, `addresses`, `badge-policy`, `inventory-policy`, `fulfillment-options`) | `IfMatchHeaderParser.Parse` / `InvalidIfMatchHeader` | Added `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);` |
| Categories / Brands | `MerchantEndpoints.CategoriesAndBrands.cs` | 4 (`PUT/DELETE categories`, `PUT/DELETE brands`) | `IfMatchHeaderParser.Parse` / `InvalidIfMatchHeader` | Added `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);` |
| Delivery Zones | `MerchantEndpoints.DeliveryZones.cs` | 2 (`PUT/DELETE delivery-zones`) | `IfMatchHeaderParser.Parse` / `InvalidIfMatchHeader` | Added `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);` |
| Inventory | `MerchantEndpoints.Inventory.cs` | 3 (`PUT inventory`, `PUT variants`, `PUT variants/{id}/inventory`) | `IfMatchHeaderParser.Parse` / `InvalidIfMatchHeader` | Added `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(...);` |
| Products | `MerchantEndpoints.Products.cs` | 4 (`PUT product`, `POST publish`, `POST archive`, `POST move-to-draft`) | `IfMatchHeaderParser.Parse` / `InvalidIfMatchHeader` | Added `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);` |

---

## 3. HTTP Semantics & Concurrency References

- **RFC 9110 §13.1.1 / §13.2 (`If-Match`):** Strong comparison only; accepts standalone `*` or a valid quoted entity-tag list. `IfMatchHeaderParser.Parse` (`src/RetailFlow.Api/Hosting/IfMatchHeaderParser.cs`) uses `EntityTagHeaderValue.TryParseStrictList`, rejects `*, "tag"` as `Invalid`, excludes weak tags (`W/"..."`), and maps missing header to `Missing`.
- **Malformed vs. Stale Distinction:**
  - **Malformed syntax** (e.g., `not-quoted-etag`, `*, "abc"`) → HTTP **`400 Bad Request`**, `code = "invalid_if_match_header"` via existing `InvalidIfMatchHeader(request)` (`MerchantEndpoints.cs:62`). Zero DB queries/mutations executed.
  - **Valid but stale ETag** (e.g., `"stale-version-token"`) → HTTP **`412 Precondition Failed`** (optimistic concurrency protection preserved).
  - **Valid wildcard `*`** → Succeeds per RFC 9110.
  - **Missing header** → Existing behavior preserved unchanged.
- **EF Core Optimistic Concurrency:** [EF Core Saving Concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency) — `RowVersion` / concurrency token mapping and `OrderPreconditionException` handling remain completely unchanged.

---

## 4. Verification & Test Evidence

| Test Run | Exit Code | Result | Duration |
|---|---:|---|---|
| Existing Merchant concurrency/settings/inventory/variants (`task-1525`: `MerchantCatalogConcurrencyTests \| MerchantCatalogAndZonesSqlIntegrationTests \| MerchantStoreSettingsSqlIntegrationTests \| MerchantProductVariantsSqlIntegrationTests \| InventoryAdjustmentTests`) | `0` | **`Passed! - Failed: 0, Passed: 12, Skipped: 0`** | 43s |
| New `EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies` (`task-1540`) | `0` | **`Passed! - Failed: 0, Passed: 1, Skipped: 0`** | 4s |
| `git diff --check` | `0` | Clean | <1s |

The new integration test exercises **all 18 modified endpoints** with malformed `If-Match` values (`not-quoted-etag` and `*, "abc"`), verifies HTTP `400` + `"invalid_if_match_header"`, verifies zero database mutations via a fresh `DbContext`, confirms stale ETag still returns **`412 Precondition Failed`**, and confirms wildcard `*` succeeds.

---

## 5. Exact Changed Files (Local Uncommitted — Stage 2 Only)

- `src/RetailFlow.Api/Merchant/MerchantEndpoints.Settings.cs` (+5)
- `src/RetailFlow.Api/Merchant/MerchantEndpoints.CategoriesAndBrands.cs` (+4)
- `src/RetailFlow.Api/Merchant/MerchantEndpoints.DeliveryZones.cs` (+2)
- `src/RetailFlow.Api/Merchant/MerchantEndpoints.Inventory.cs` (+3)
- `src/RetailFlow.Api/Merchant/MerchantEndpoints.Products.cs` (+4)
- `tests/RetailFlow.Api.IntegrationTests/MerchantCatalogConcurrencyTests.cs` (+125)
- `doc/06-security/RF-STORE-OWNERSHIP-10-If-Match-Consistency-Verification.md` (this report)

---

## 6. Remaining Risks & Out-of-Scope Items

- Local Stage 2 changes are uncommitted; remote GitHub Actions CI has not yet executed them.
- `deploy/sql/apply-runtime-object-permissions.sql` and the 6 open governance decisions in `Equal-Ownership-Governance-Decisions.md` remain unchanged and pending external/Project Owner approval.
- Existing `MerchantEndpoints.cs` helper and `IfMatchHeaderParser.cs` were reused directly with zero abstraction churn.
