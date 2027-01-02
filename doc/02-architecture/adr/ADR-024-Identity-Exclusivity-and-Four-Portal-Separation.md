# ADR-024: Identity Exclusivity and Four-Portal Separation

**Architecture Decision:** `Pending Owner Formal Sign-Off` *(core business invariants confirmed by Owner on `2026-12-30`–`2026-12-31`; merge of PR #164 does **not** approve unresolved decisions — see `OD-PORTAL-01`..`05` status table below)*
**Implementation Status:** `Merged to main` *(PR #164 @ `46d4c21`, superseded by `main` @ `2955cbd` via PR #169; `CO-04` Company Password Recovery remains deferred; local `PORTAL-F03`/`PORTAL-F05` remediation batch pending PR & CI)*
**Verification Status:** `main @ 2955cbd: RetailFlow CI #1447 (53276792610) completed/success (8/8 SQL shards, 3/3 Playwright shards); Security #892 (53276792611) completed/success | PR #169 head 63fc99f: CI #1446 (53211371854) completed/success, Security #891 (53211371770) completed/success` *(Historical PR #164 snapshot: `c0791fe` `CI #53014548471` `15/15`, `Security #53018218878`)*
**Date:** `2026-12-31` *(Reconciliation Addendum: `2027-01-02`)*
**Owner / Approver:** Project Owner
**Baseline:** `main` @ `46d4c21438a0a517e03aea93649f94714013dc90` *(merge of PR #164 from `feature/f01b09-invitation-security-remediation` @ `c0791fe`)*
**Related Records:** [ADR-022](./ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) (`Accepted`), [ADR-023](./ADR-023-F01-Service-Layer-Actor-Authorization-and-Governance-Boundaries.md) (`OD-1`–`OD-4` Accepted; `OD-5` Pending), [Identity-Exclusivity-and-Portal-Architecture.md](../../06-security/Identity-Exclusivity-and-Portal-Architecture.md)

> **Hard Project Gate:** Model C Stage 3 remains **`PROHIBITED`**. Nothing in this ADR or its implementation authorizes starting Stage 3.

---

## Context

At `9b887c4`, RetailFlow uses a single shared `AspNetUsers` table (`RequireUniqueEmail = false`), a single session cookie scheme (`__Host-RetailFlow.Session` / `IdentityConstants.ApplicationScheme`), a shared store login endpoint (`POST /api/stores/{slug}/auth/login`) where `ResolveSingleStoreRole` silently prefers `MerchantOwner` over `Customer`, and a shared `MerchantPortal` authorization policy covering both the Company Dashboard and the Store Management Dashboard.

On `2026-12-30`, the Project Owner confirmed a binding business decision establishing **four distinct application portals** and **five mutually exclusive identity categories**. This ADR documents the confirmed business boundaries separately from unresolved technical design decisions (`OD-PORTAL-01`..`05`).

---

## Confirmed Business Decisions (`Binding`)

1. **Portal 1 — Platform Admin Dashboard (`PlatformAdmin`):** Exclusively for platform administration (`StoreId IS NULL`). Must not have merchant or store memberships and must not act as `FoundingOwner`, `StoreManager`, `StoreStaff`, or `Customer`.
2. **Portal 2 — Merchant / Company Dashboard (`FoundingOwner`):** Exclusively for company-level governance. One `FoundingOwner` identity belongs to one `MerchantAccount` only. Appoints `StoreManager`s; must not act as `StoreManager`, `StoreStaff`, or `Customer`.
   - **Company Profile (`Owner Confirmed 2026-12-31`):** Just like `Store`, `MerchantAccount` has **`Name`** (existing), **`Slug`** (new — required, unique), and **`LogoUrl`** (new — optional). Company dashboard and login may reference `/company/{companySlug}` without any `StoreId`.
   - **StoreId-Free Company Login (`Direction Confirmed 2026-12-30`):** Add dedicated `IdentityScopeType.Company` (`MerchantAccountId` scope, `StoreId = NULL`) with `/api/company/auth/*` (or `/api/companies/{companySlug}/auth/*`) — subject to resolving audit blockers `CO-01`–`CO-05` before implementation.
   - **Preserved Domain Decision:** `FoundingOwner` remains a designation via `MerchantAccount.FoundingOwnerMembershipId` + `MerchantAccountMembershipRole.Owner`. Do **not** introduce `FoundingOwner`, `PrimeOwner`, `PrimaryOwner`, or `SecondaryOwner` enum roles.
3. **Portal 3 — Store Management Dashboard (`StoreManager` or `StoreStaff`):** Mutually exclusive identity categories sharing one dashboard with distinct backend-enforced permissions. Neither may be `FoundingOwner`, `PlatformAdmin`, or `Customer`, access the Company Dashboard, or access another `MerchantAccount`.
   - **`StoreStaff` Onboarding (`Owner Decision Update 2026-12-30`):** Reverted from Direct Add back to **`StoreManager`-issued invitation** (`InvitationScope.Store`, `MerchantAccountMembershipRole.Member`, `StoreMembershipRole.StoreStaff`). Accepting creates a dedicated new `StoreStaff` identity (never converts `Customer` accounts). Direct `POST /team/staff` is slated for `410 Gone` retirement once invitation onboarding is implemented (supersedes the earlier `2026-12-30` Direct Add clause in `F01B-09`/`ADR-022`).
   - *Verified Current Fact:* `MerchantAccountMembership(Member)` is currently a required composite-FK parent for `StoreMemberships` (`FK_StoreMemberships_MerchantAccountMemberships_AccountId_MembershipId`) and does **not** grant `Owner`/`Admin` access on Company endpoints (`MerchantAccountEndpoints.Company.cs:72`, `MerchantAccountEndpoints.cs:55,86`). It must never be treated as Company Dashboard eligibility.
4. **Portal 4 — Customer Storefront (`Customer`):** Exclusively for authenticated storefront customers. Guest browsing and guest checkout remain separate from authenticated `Customer` identity.
5. **System-Wide Invariants (`I-01`–`I-08`):** One category per `User`; one portal per category; no cross-category membership; no implicit conversion; no cross-company reuse; mandatory server-side/service-layer enforcement; fail closed on ambiguity; explicit reconciliation with zero silent deletion/conversion.

---

## Decision Drivers

- Enforce OWASP ASVS 5.0.0 Level 2 (`V6.3.2` L1 default accounts, `V6.3.3` L2 MFA, `V6.3.4` L2 consistent multi-pathway auth controls, `V7`, `V8.1`–`V8.4.1`) across all four portals.
- Prevent `ClaimsPrincipal` identity merging across authentication schemes in ASP.NET Core 10.
- Avoid relying on SQL Server `CHECK` constraints for cross-table invariants they cannot enforce.
- Ensure existing-data reconciliation strictly precedes enforcing database uniqueness constraints.
- Preserve existing `ADR-022` `FoundingOwner` designation and `L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6` application-lock hierarchy.

---

## Options Considered (`Unresolved Owner Decisions`)

### A. Identity Category Single Source of Truth (`OD-PORTAL-05`)
1. **Persisted discriminator column on `AspNetUsers`** (`IdentityCategory`): O(1) lookup, enables FK/trigger enforcement; requires backfill and drift protection.
2. **Derived resolver only** (`IIdentityCategoryResolver`): Zero schema change; acceptable only as a **transitional** guard, not the final DB-enforced guarantee.
3. **Central `UserIdentityCategories` registry table** (`PK (UserId)` + `Category`): Strongest relational enforcement via composite FK `(UserId, Category)`; highest migration complexity.

### B. Authentication & Portal Session Isolation (`OD-PORTAL-02`)
1. **Single cookie scheme (`__Host-RetailFlow.Session`) + mandatory `portal` claim:** On a single origin, allows only one active portal session per browser; combined with Option 3 (Four Portal Origins + host-only `__Host-RetailFlow.Session` cookies), supports simultaneous multi-portal browser sessions with zero `ClaimsPrincipal` merging risk.
2. **Four named cookie schemes (`__Host-RF.Platform`, `.Company`, `.Store`, `.Customer`):** Simultaneous multi-portal browser sessions; each portal policy **must** specify only its single scheme (never a union) to prevent ASP.NET Core 10 `ClaimsPrincipal` merging.
3. **Separate portal origins/hosts:** Strongest Same-Origin browser isolation; requires DNS/TLS/proxy/hosting changes.

### C. Email Uniqueness & Multiple Scoped Identities (`Confirmed Owner Decision 2026-12-31`)
1. **Multiple Scoped Identities (Selected):** The same human (`NormalizedEmail`) may hold **separate `UserId` accounts** across different categories — each with its **own independent password** (user may choose the same or different password value per role).
2. **Same-Store Rule:** `Customer` + `StoreManager` **or** `Customer` + `StoreStaff` are **allowed** in the same store (distinct `UserId`s). **`StoreManager` + `StoreStaff` in the same store are strictly forbidden.**
3. **Single-Company Exclusivity (`Confirmed 2026-12-31`):** A human (`NormalizedEmail`) may belong to **at most one `MerchantAccount`** across all merchant roles (`FoundingOwner`, `StoreManager`, `StoreStaff`). Within that **same** company, multiple separate `UserId` accounts (including a `FoundingOwner` inviting their own email as `StoreManager` of their own store) are allowed; across **different** companies they are strictly rejected (`CrossCompanyIdentityConflict`).
4. **Customer Anywhere (`Confirmed 2026-12-31`):** The same email may register as `Customer` in **any store of any company** (separate `UserId` + own password).
5. **`PlatformAdmin` Exception:** Strictly exclusive — cannot share email with any `FoundingOwner`, `StoreManager`, `StoreStaff`, or `Customer` account.
6. **DB Index:** `UX_AspNetUsers_StoreId_Category_NormalizedEmail` (`(StoreId, IdentityCategory, NormalizedEmail) WHERE [StoreId] IS NOT NULL`).

---

## Individual `OD-PORTAL` Decision Status (`2026-12-31`)

| Decision | Topic | Status | Summary |
|---|---|---|---|
| `OD-PORTAL-01` | Multi-store assignment within same company | `Accepted (Direction)` | Allowed within the same `MerchantAccount` only (`One Human -> One MerchantAccount` across `FoundingOwner`/`StoreManager`/`StoreStaff`). |
| `OD-PORTAL-02` | Cookie / origin topology | `Accepted Design (2027-01-02) — Implementation in Progress (PR #172)` | Four distinct portal origins (`platform.*`, `company.*`, `merchant.*`, `storefront.*`) + one shared `IdentityConstants.ApplicationScheme` + `SqlSessionTicketStore` + host-only `__Host-RetailFlow.Session` + mandatory `rf:portal` claim. See gate-by-gate status table below; `OD-5` remains `Pending` and `Edge TLS` passing in `CI #1473` does not imply `CI #1473` passed overall. |
| `OD-PORTAL-03` | Email uniqueness scope | `Accepted / Resolved` | Multiple Scoped Identities selected (`UX_AspNetUsers_StoreId_Category_NormalizedEmail`, `UX_AspNetUsers_Platform_NormalizedEmail`, `PlatformAdmin` globally exclusive, `Customer` anywhere). |
| `OD-PORTAL-04` | Legacy conflict reconciliation policy | `Resolved (N/A on Dev DB)` | Current dev DB contains only `PlatformAdmin`; read-only reconciliation audit remains required before any production/non-empty DB rollout. |
| `OD-PORTAL-05` | Identity category SSoT representation | `Accepted / Implemented` | Persisted `AspNetUsers.IdentityCategory` discriminator (`CK_AspNetUsers_IdentityCategory`) + `IdentityExclusivityGuard` + `L0` lock via `TransactionLockCoordinator`. |

## Remediation Status (Merged in PR #164 — `main` @ `46d4c21`)

- **Implemented & Merged (`PR #164`):** `L0` `IdentityEmail` lock + `TransactionLockCoordinator` (`L0 -> L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6`), `IdentityExclusivityGuard`, `MerchantMembershipService` `L0` enforcement on create/revoke/suspend/reactivate, `PlatformMerchantAccountService` `FoundingOwnerUserId`/`FoundingOwnerEmail` exclusivity, `RevokeStoreInvitationAsync` with mandatory `expectedStoreId`, `SignInStoreUserAsync` fallback removal, `SignInCompanyFoundingOwnerAsync` `FoundingOwnerMembershipId` check, `RetailFlowIdentityScopeMiddleware` `Company` scope resolution, `ScopedUserStore` async `Company` scope + `CreateAsync` block + `ICategoryAwareUserLookup` + `AmbiguousIdentityLookupException` (`409`) + `UpdateAsync` DB-backed email-change guard, `TestIdentityProvisioner` replacing `IAuthService.CreateMerchantOwnerAsync`, `storeTeamAuthApi` login route alignment, and Playwright fixture alignment (`3bd97aa`, `c0791fe`).
- **Open / Deferred:**
  - `Company Password Recovery` lifecycle (`CO-04` — separate work package after authentication/recovery requirements are locked).
  - Independent UI review confirmation for `MerchantOwnersSection.tsx` / `owners.ts` removal (deleted in PR #164).
  - Pending `RetailFlow CI #53018394047` completion on `main` @ `46d4c21` (SQL Integration Shards 1–3 were still running at check time; PR head `c0791fe` passed `15/15` in `#53014548471`).
  - Owner formal sign-off on `ADR-024` (`OD-PORTAL-02` **Accepted Design — Implementation Pending** as of `2027-01-02`; `OD-PORTAL-01` Accepted Direction) and `ADR-023` `OD-5` (`Pending Owner Decision`).

## `OD-PORTAL-02` — Authentication Cookie and Portal Origin Topology (`Accepted — 2027-01-02`)

**Gate-by-Gate Status (`PR #172`):**

| Component / Gate | Status |
|---|---|
| `OD-PORTAL-02` Design Decision | `Accepted — 2027-01-02` |
| Backend / Middleware / Ticket Store | `Implemented in code — CI validation pending` |
| SQL & Redis Integration | `In Progress — PR #172` |
| Playwright 4-Origin E2E | `In Progress — PR #172` *(Playwright verifies host routing & cookie isolation with `ignoreHTTPSErrors: true`; `Edge TLS / Nginx` verifies TLS/SAN cert validation)* |
| Nginx & Edge TLS | `Passed — Edge TLS job in CI #1473` *(does not imply CI #1473 passed)* |
| Production DNS / TLS deployment | `Pending — Out of scope for PR #172` |

### 1. Selected Architecture
- **Four Portal Origins / Hostnames:** `platform.*` (`PlatformAdmin`), `company.*` (`FoundingOwner`), `merchant.*` (`StoreManager` / `StoreStaff`), and `storefront.*` (`Customer`) — routed same-origin (`/api/...` on each portal hostname) behind a trusted Reverse Proxy to the shared `.NET 10` Product Host (`RetailFlow.Api`).
- **No Central Shared API Hostname:** Never route all four portals through a shared `api.*` hostname, which would collapse cookie origin isolation.
- **No Multi-Scheme Authorization Unions:** Retain a single `IdentityConstants.ApplicationScheme` and `SqlSessionTicketStore` (avoiding ASP.NET Core multi-scheme `ClaimsPrincipal` merging).

### 2. Approved Cookie & `rf:portal` Claim Contract
| Property | Approved Value |
|---|---|
| Authentication Scheme | `IdentityConstants.ApplicationScheme` |
| Ticket Store | `SqlSessionTicketStore` |
| Cookie Name | `__Host-RetailFlow.Session` |
| `Secure` | `Always` |
| `HttpOnly` | `true` |
| `Path` | `/` |
| `Domain` | Unspecified (Host-only) |
| `SameSite` | `Lax` (defense-in-depth only) |

| Persisted `IdentityCategory` | Mandatory `rf:portal` Claim |
|---|---|
| `PlatformAdmin` | `platform` |
| `FoundingOwner` | `company` |
| `StoreManager` / `StoreStaff` | `merchant` |
| `Customer` | `storefront` |

### 3. Mandatory Security & Implementation Guardrails
1. **Host Boundary Protection:**
   - Pin the four exact portal hostnames in `AllowedHosts` (no wildcard `*`).
   - Accept `X-Forwarded-Host` **only** from the trusted Reverse Proxy (`KnownProxies` / `KnownNetworks`), which strips client-supplied `Forwarded` headers and forwards canonical `Host`.
   - Reject unknown `Host` values and block direct external access to Product Host bypassing the approved Reverse Proxy.
2. **`rf:portal` Validation Responsibilities (ASP.NET Core 10 `ITicketStore` + Cookie Events):**
   - `SqlSessionTicketStore.StoreAsync`: validate on session issuance.
   - `SqlSessionTicketStore.RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)`: validate `rf:portal` against `httpContext.Request.Host.Host` on ticket retrieval.
   - `SqlSessionTicketStore.RenewAsync`: revalidate on session renewal.
   - `RetailFlowCookieEvents.ValidatePrincipal`: per-request validation of request `Host`, `rf:portal` claim, and current persisted `IdentityCategory` in SQL Server (not cookie claims alone).
   - `RetailFlowIdentityScopeMiddleware`: establish required scope/context.
   - Authorization Policies + explicit `PortalKind` (or equivalent) endpoint metadata distinguishing `merchant` vs `storefront` (`IdentityScopeMetadata.Store` alone does not distinguish them).
3. **`SameSite` Boundaries & CSRF Defense-in-Depth:**
   - Subdomains under the same root domain are different origins but may be browser `same-site`. Retain `SameSite=Lax` as defense-in-depth only, and keep `X-CSRF: 1`, rejection of `Sec-Fetch-Site: same-site` and `cross-site` on unsafe protected requests, strict `Origin`/`Referer` comparison, zero Credentialed CORS, and `credentials: 'same-origin'` in the frontend API client.
4. **Future Subdomain / Untrusted Content Guard:**
   - Never host untrusted or user-uploaded content on subdomains within the same security domain without re-evaluating `SameSite` and Subdomain Takeover risks (including any future Merchant Custom Domains or user-hosted subdomains).

### 4. Required Acceptance Tests (Before Marking `OD-PORTAL-02` Implemented)
- `Customer` and `StoreManager` logged in simultaneously on their respective portal origins both remain active.
- Request to Platform using Company cookie is rejected.
- Copying `__Host-RetailFlow.Session` from one portal host to another is rejected (`rf:portal` mismatch).
- Changing `IdentityCategory` in SQL Server invalidates/rejects the existing session.
- `POST` from Company origin to Merchant host returns `403`.
- Request with unknown `Host` / `Origin` is rejected.
- `Customer` logout does not revoke `Company` or `Merchant` sessions.
- Expired `SessionTicket` is rejected even if the browser still holds the cookie.

## Decision (Partially Accepted — `OD-PORTAL-02` Design Accepted; `OD-5` Pending)

- **Confirmed:** 4-portal / 5-category model, `FoundingOwner` designation rule, `I-01`–`I-08` invariants, `OD-PORTAL-02` (`Accepted Design — Implementation Pending` as of `2027-01-02`), and 10-phase roadmap ordering (conflict reconciliation **strictly before** enforcing DB constraints).
- **Recommended Architecture (implementation pending):** Split `MerchantPortal` into explicit deny-by-default portal authorization policies with `PortalKind` metadata; enforce `I-01`–`I-07` at endpoint, resource-handler, and trusted service layers.
- **Unresolved (require explicit owner decision):** `ADR-023` `OD-5` (`Proposed — Pending Owner Decision`). (`OD-PORTAL-01` is `Accepted (Direction)`; `OD-PORTAL-02` is `Accepted Design — Implementation Pending`; `OD-PORTAL-03`–`05` are `Accepted`/`Resolved`.)

---

## Consequences & Risks

- **Positive:** Eliminates privilege blending across Customer/Merchant/Store/Platform roles; closes confirmed service-layer gaps (`F01`, `F02`, `F03`, `F05`) and UI mismatch (`F06`); aligns with ASVS 5.0.0 L2.
- **Risks & Constraints:**
  - Enforcing strict unique indexes before completing read-only inventory and owner-approved reconciliation will fail migrations or risk silent data loss.
  - Under ASP.NET Core 10, cookie names (`__Host-*`) and frontend routes are **not** security boundaries; combining multiple schemes in an authorization policy forms a **union** and merges identities.
  - Under SQL Server (`ver17`), `CHECK` constraints are row-level, pass `UNKNOWN`/`NULL`, and are **not** validated on `DELETE`.

---

## Evidence & Official References

- `CODE` (verified at `9b887c4`):
  - `src/RetailFlow.Infrastructure/Stores/PlatformMerchantAccountService.cs` (`F01` `:225-232`, `F05` `:46-149`)
  - `src/RetailFlow.Infrastructure/Identity/StoreMembershipService.cs` (`F02` — `0` `IsActive` checks)
  - `src/RetailFlow.Infrastructure/Identity/MerchantAccountInvitationService.cs` (`F03` — `CreateAsync`/`:61`, `ResendAsync`/`:400`)
  - `src/RetailFlow.Infrastructure/Persistence/Configurations/MerchantAccountMembershipConfiguration.cs` (`F04`)
  - `web/src/api/endpoints/merchant/owners.ts` & `MerchantOwnersSection.tsx` (`F06`)
  - `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` (`MerchantPortal`, cookie scheme)
  - `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs` & `RetailFlowCookieEvents.cs`
  - `src/RetailFlow.Infrastructure/DependencyInjection.cs` (`RequireUniqueEmail = false`, `RequireConfirmedEmail = true`)
- `STANDARD`:
  - ASP.NET Core 10 Authentication Overview: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/?view=aspnetcore-10.0
  - ASP.NET Core 10 Authorize with a Specific Scheme: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/authorize-with-a-specific-scheme?view=aspnetcore-10.0
  - ASP.NET Core 10 Policy-Based Authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0
  - ASP.NET Core 10 Resource-Based Authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0
  - ASP.NET Core 10 Cookie Auth & `ValidatePrincipal`: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0
  - ASP.NET Core 10 Identity Configuration: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0
  - ASP.NET Core 10 Identity API Authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-api-authorization?view=aspnetcore-10.0
  - EF Core 10 Indexes / FKs / Transactions / Concurrency: https://learn.microsoft.com/en-us/ef/core/modeling/indexes | https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys | https://learn.microsoft.com/en-us/ef/core/saving/transactions | https://learn.microsoft.com/en-us/ef/core/saving/concurrency
  - SQL Server (`ver17`) Unique/Check, Filtered Indexes, `CREATE INDEX`, `sp_getapplock`: https://learn.microsoft.com/en-us/sql/relational-databases/tables/unique-constraints-and-check-constraints?view=sql-server-ver17 | https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes?view=sql-server-ver17 | https://learn.microsoft.com/en-us/sql/t-sql/statements/create-index-transact-sql?view=sql-server-ver17 | https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17
  - OWASP ASVS 5.0.0 (`V6`, `V7`, `V8`): https://github.com/OWASP/ASVS/blob/master/5.0/en/0x15-V6-Authentication.md | https://github.com/OWASP/ASVS/blob/master/5.0/en/0x16-V7-Session-Management.md | https://github.com/OWASP/ASVS/blob/master/5.0/en/0x17-V8-Authorization.md
  - OWASP Cheat Sheets: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html | https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html

---

## Reconciliation & Closure Addendum (`2027-01-02` — `main` @ `2955cbd`)

- **CI Evidence (`PR #169` & `main` @ `2955cbd`):**
  - `PR #169` (`63fc99f`): `RetailFlow CI #1446` (`53211371854` `completed/success`) and `Security #891` (`53211371770` `completed/success`).
  - `main` @ `2955cbd`: `RetailFlow CI #1447` (`53276792610` `completed/success` — `8/8` SQL shards, `3/3` Playwright shards, Redis/Backup/Container/Publish) and `Security #892` (`53276792611` `completed/success`).
- **Local Remediation Batch (`2027-01-02` — `Implemented Locally -> Targeted Tests Passed -> Pending Independent Review -> Pending Full CI`):**
  - `PORTAL-F03`: Generalized `MerchantInvitationPolicy.IsAllowedContract` in `MerchantAccountInvitationService.CreateAsync` before opening a transaction (`InvalidInvitationContract`) and added it to `ResendAsync` under lock (`ForbiddenInvitationContract`).
  - `PORTAL-F05`: Required non-nullable `ICurrentActorAccessor` in `PlatformMerchantAccountService`, enforced `RequireActivePlatformAdminAsync` in `ListAsync`/`GetByIdAsync` before any data read, and added `u.IdentityCategory == IdentityCategory.PlatformAdmin` in `MerchantGovernanceAuthorization.IsActivePlatformAdminAsync` (with defensive category/role mismatch and post-deactivation HTTP tests).
  - **Local Verification:** `dotnet build RetailFlow.slnx -c Release` (`0` Errors; `0` warnings in `src/` and `IntegrationTests`; `4` pre-existing `CS0618` warnings in `RetailFlow.Domain.UnitTests/MerchantInvitationTests.cs`), `RetailFlow.Domain.UnitTests` (`138/138`), and targeted LocalDB SQL integration tests (`F01b09InvitationAndTeamModelTests`, `PortalF05PlatformMerchantAccountAuthzTests`, `PlatformMerchantAccountGovernanceTests`, `Adr024ExclusivityRemediationTests`, `PlatformFreshMfaAndAuditRollbackTests`, plus `IsActivePlatformAdminAsync` callers). Full CI, Playwright E2E, and Security gates on the new changes remain pending.
- **Open Gates (Unchanged):** `ADR-023` `OD-5` remains **`Pending Owner Decision`**; `OD-PORTAL-02` is **`Accepted Design — Implementation Pending`** (`2027-01-02`); `PORTAL-F03`/`PORTAL-F05` merged into `main` @ `3edddb4` (PR `#170`); **Model C Stage 3 remains `PROHIBITED`**; `M0 = HOLD`; `M1 = BLOCKED`; `PRODUCTION_READINESS = BLOCKED`.
