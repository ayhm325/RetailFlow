# ADR-021: Merchant Ownership Lifecycle, Last-Owner Protection & Suspension Policy

> **Historical clarification note (`2026-12-29`):** Original accepted text below is preserved unchanged. For Model C Stage 2+, [ADR-022](./ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) clarifies that ownership-membership **governance** operations (adding/revoking Additional Owners) belong exclusively to the Founding Owner (not Additional Owners), while preserving equal operational capabilities, last-active-owner protection, suspension kinds, Fresh TOTP, and `410 Gone` retirement. Implementation is not yet authorized.

- **Status:** Accepted
- **Date:** 2026-12-26
- **Decision Authority:** Project Owner (approved 2026-12-26)
- **Task:** `RF-STORE-OWNERSHIP-11`
- **Extends:** [`ADR-020 — Equal Store Ownership Model`](./ADR-020-Equal-Store-Ownership-Model.md)
- **Preserves:** `ADR-019` (Model C), `D-03` (`PlatformAdmin` sole platform role), `D-04` (atomic `PlatformAuditLogs`)

## 1. Context

`ADR-020` established Equal Store Ownership (`AspNetUsers.StoreId` + `MerchantOwner`, zero Primary/Secondary Owner hierarchy). Five operational governance questions remained open in `doc/06-security/Equal-Ownership-Governance-Decisions.md` and were explicitly approved by the Project Owner on 2026-12-26.

## 2. Decisions

### D-01 — Merchant-Side Equal Ownership Management
All active `MerchantOwner` accounts in a Store share equal ownership-management authority through merchant-facing endpoints (`/api/stores/{slug}/merchant/owners` and `/api/stores/{slug}/merchant/owner-invitations`): list owners, list invitations, invite owner, resend pending invitation, revoke pending invitation, deactivate owner, and reactivate eligible owner. No Primary Owner, `StoreOwnerships` table, rank, or creation-order privilege is introduced.

### D-02 — Last Active Owner Protection
An `Active` Store must never be left with zero active `MerchantOwner` accounts. All owner-deactivation paths (merchant-side and `PlatformAdmin`-side) acquire a transaction-scoped exclusive SQL Server application lock (`sys.sp_getapplock`, `RetailFlow:StoreLifecycle:{storeId:N}`, `LockOwner = Transaction`, `LockTimeout = 5000 ms`, negative return code fails closed) **before** acquiring any per-user `UserSession` lock, re-read store status and active owner count inside the transaction, and reject deactivation with a conflict error when count ≤ 1.

### D-03 — Temporary vs. Security Store Suspension
`Stores.SuspensionKind` (`short`: `None = 0`, `Temporary = 1`, `Security = 2`, `LegacyUnknown = 3`) explicitly distinguishes suspension intent:
- **Temporary:** Preserves pending `MerchantInvitations` and customer `SessionTickets` (with unchanged expiry). Store status blocks normal access until reactivation.
- **Security:** Atomically revokes all pending `MerchantInvitations` and deletes all customer `SessionTickets` for the Store (while preserving invitation history and audit records). Reactivation never restores revoked invitations or sessions.
- **LegacyUnknown:** Historical `Status = Suspended (3)` rows are migrated to `LegacyUnknown (3)` without destructive inference or retroactive revocation.

### D-04 — Fresh TOTP Step-Up Scope
Merchant-side high-impact access mutations require Fresh TOTP (recovery codes rejected, atomic `LastUsedTotpTimeStep` replay prevention, durable failure tracking, independent persistence):
- **Required:** Invite `MerchantOwner`, Resend invitation (issues new token), Deactivate `MerchantOwner`, Reactivate `MerchantOwner`.
- **Not required:** Read-only owner/invitation listings, Revoke pending invitation.

### D-05 — Retire Legacy Direct Merchant Owner Creation
`POST /api/platform/stores/{storeId}/merchant-owner` is unconditionally retired in **all** deployable environments (Development, Staging, Production), returning HTTP `410 Gone`, `Cache-Control: no-store`, and `code = "LEGACY_DIRECT_OWNER_CREATION_DISABLED"` without request-body binding.

## 3. Explicitly Deferred
- Store closure, archival, hard/soft deletion, and financial/order/audit retention policies.
- Multi-store-per-user membership (remains under `ADR-019`).

## 4. Official References
- [ASP.NET Core Policy-based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies)
- [ASP.NET Core Resource-based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based)
- [ASP.NET Core MFA](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/mfa)
- [EF Core Transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions)
- [SQL Server `sp_getapplock`](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql)
- [OWASP Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html), [Transaction Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Transaction_Authorization_Cheat_Sheet.html), [Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html), [Logging](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html)
