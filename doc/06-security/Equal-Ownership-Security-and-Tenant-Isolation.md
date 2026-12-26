# Equal Ownership Model — Security & Tenant Isolation Report (`RF-STORE-OWNERSHIP-05`)

**Task ID:** `RF-STORE-OWNERSHIP-05`  
**Baseline:** `feature/store-ownership-governance` @ `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5`

---

## 1. Verified Security Strengths
- **`StoreId` trust boundary:** Every merchant endpoint passes `IStoreRequestContextAccessor.Current!.StoreId` (resolved from `{slug}` and matched against signed `store_id` claim via `TenantClaimMatchEndpointFilter.cs:8-37`) — never client DTO/query/header `StoreId`.
- **EF Core safety:** **0** occurrences of `IgnoreQueryFilters` in `src/`. All raw SQL calls are parameterized `sp_getapplock` or parameterized `FromSqlInterpolated` with explicit `WHERE StoreId = {storeId}` (`CustomerReturnService.cs:153-157`).
- **Exports & media:** `POST /products/export` is scoped by `StoreId`, capped at 1,000 rows, sanitized with `CsvExportSanitizer`. Product images are URL metadata scoped by `StoreId` + `ProductId` (no binary file upload/download surface).
- **Caching:** Zero `IMemoryCache`/`IDistributedCache`/`HybridCache` usage in `src/`; `StackExchange.Redis` is rate-limiting only.
- **Concurrency:** `IfMatchPrecondition` + SQL `RowVersion` enforced across settings, zones, categories, brands, products, variants, inventory, orders, finance sessions (`+ sp_getapplock`), stock counts (`+ InventoryCountLockGuard`), returns (`+ UPDLOCK, HOLDLOCK`), and saved order views (`+ sp_getapplock`).
- **Audit & Secret Hygiene (`D-04`):** `PlatformAuditLogs` restricted to `PlatformAdmin` (`Export` requires `PlatformSecurity`), protected by committed append-only `PlatformAuditLogPermissionGate` (`SELECT=1, INSERT=1, UPDATE=0, DELETE=0`). Zero passwords, TOTP codes, recovery codes, or tokens found in `Audit:` log calls.

---

## 2. Confirmed Findings by Severity

| ID | Severity | Component / Lines | Finding & Impact |
|---|---|---|---|
| `EO-01` | **Medium** | `web/src/features/merchant/components/MerchantFeedbackBanners.tsx:148-151` | Case-sensitive `error.code === 'MFA_SETUP_REQUIRED'` / `'MFA_VERIFICATION_REQUIRED'` / `'TENANT_MISMATCH'` vs lowercase mapping in `error-messages.ts:147,160,164`. Can hide MFA recovery UI if backend emits lowercase codes. |
| `EO-02` | **Medium** | `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs:577-641` | `SuspendStoreAsync` leaves `Pending` `MerchantInvitations` unrevoked (re-activatable if store reactivated before expiry), leaves `Customer` `SessionTickets` intact, and does not purge `MfaChallenges`. |
| `EO-03` | **Medium** | `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs:641-647` | `AcceptMerchantInvitationAsync` restores `_scopeAccessor` only when `previousScope is not null`, leaving scope populated if caller entered with `null`. |
| `EO-04` | **Low** | `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs:156-277` | `DeactivateMerchantOwnerAsync` deletes `SessionTickets` & rotates `SecurityStamp` but leaves stale `MfaChallenges` rows (blocked at runtime via `user.IsActive`). |
| `EO-05` | **Low** | `src/RetailFlow.Infrastructure/Identity/AuthService.Registration.cs:137-210` | Deprecated non-Production `CreateMerchantOwnerAsync` skips `StoreStatus.Active` check and sets `EmailConfirmed = false` without enqueuing confirmation. |
| `EO-06` | **Low** | `src/RetailFlow.Infrastructure/Persistence/Configurations/MerchantInvitationConfiguration.cs:90-91` | `IX_MerchantInvitations_TokenHash` is non-unique (defense-in-depth improvement). |
| `EO-07` | **Low** | `MerchantEndpoints.{Settings,CategoriesAndBrands,DeliveryZones,Inventory,Products}.cs` | Missing upfront `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);` (fails closed inside `IfMatchPrecondition.EnsureMatches` with `ArgumentException`, minor error-code inconsistency). |
| `EO-08` | **Low** | `web/src/api/contracts/platform.ts:54`, `PlatformAdminStoreDirectoryCard.tsx:194-201` | Display-only naming drift `primaryMerchantEmail` (no auth impact). |
| `EO-09` | **Low** | `web/src/features/platform-admin/components/PlatformAdminAccessCard.tsx:13-18` | Still lists scoped platform roles relative to `RF-STORE-OWNERSHIP-01` `D-03`. |

---

## 3. Official References
- OWASP Authorization Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html
- OWASP .NET Security Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/DotNet_Security_Cheat_Sheet.html
- EF Core Global Query Filters: https://learn.microsoft.com/ef/core/querying/filters
- EF Core Handling Concurrency Conflicts: https://learn.microsoft.com/ef/core/saving/concurrency
- EF Core Transactions: https://learn.microsoft.com/ef/core/saving/transactions
