# Equal Ownership — Governance Decisions Awaiting Approval (`RF-STORE-OWNERSHIP-06`)

**Status:** `Proposed — Awaiting Project Owner Approval`  
**Authoritative Baseline:** [`ADR-020`](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md)

---

## 1. Merchant-Side Equal Ownership Management Capabilities
- **Question:** Should active `MerchantOwner` accounts gain merchant-facing endpoints & UI to list co-owners, view/invite/resend/revoke invitations, and deactivate/reactivate co-owners (currently `PlatformAdmin`-only)?
- **Why it matters:** `ADR-020` specifies equal *operational and ownership-management* permissions, yet zero merchant-side owner-management endpoints exist today.
- **Options:** (A) Keep `PlatformAdmin`-only for MVP; **(B — Recommended)** Add scoped `/api/stores/{slug}/merchant/owners` and `.../invitations` endpoints reusing existing `PlatformStoreService` / `AuthService` invitation logic and `D-04` audit logging, with **zero** Primary Owner hierarchy.

## 2. Last Active Owner Invariant
- **Question:** Must an `Active` Store be blocked from losing its last active `MerchantOwner` (mirroring `LastPlatformAdminBlocked`)?
- **Options:** (A) Allow zero active owners (recoverable by `PlatformAdmin`); **(B — Recommended)** Block deactivating/removing the last active `MerchantOwner` of an `Active` store inside a `sp_getapplock`/transaction guard (works equally for all owners with zero hierarchy).

## 3. Store Suspension Policy (`EO-02`)
- **Question:** On `SuspendStoreAsync`, should pending `MerchantInvitations` be permanently revoked and `Customer` `SessionTickets` deleted, or kept inactive during temporary suspension?
- **Options:** (A) Keep invitations & customer sessions inactive until reactivation; **(B — Recommended for security suspensions)** Differentiate temporary suspension from security suspension, revoking pending invitations and customer sessions on security suspension.

## 4. `D-02` Fresh TOTP Scope Clarification
- **Question:** Since `TransferPrimaryOwnership` no longer exists under `ADR-020`, which future equal-owner management operations require Fresh TOTP (`VerifyStepUpCredentialsAsync`, currently used only for 2FA disable/replace)?
- **Recommendation:** Require Fresh TOTP for **high-impact access mutations** (inviting a `MerchantOwner`, deactivating/reactivating a `MerchantOwner`, closing a store), and **not** for read-only owner listings.

## 5. Legacy Direct Merchant Owner Creation (`EO-05`)
- **Question:** Retire `POST /api/platform/stores/{storeId}/merchant-owner` completely (currently `410 Gone` in Production, still active in non-Production)?
- **Recommendation:** Retire across all non-test environments so Staging matches Production and uses the canonical invitation workflow.

## 6. Store Closure / Deletion Lifecycle
- **Question:** Define whether RetailFlow needs soft-delete/archive/close store semantics beyond `Suspended` / `Rejected`, and confirm financial/order/audit retention periods.
