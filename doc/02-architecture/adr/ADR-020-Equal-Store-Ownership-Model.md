# ADR-020: Equal Store Ownership Model

> **Historical clarification note (`2026-12-29`):** Original accepted text below is preserved unchanged. For Model C Stage 2+, [ADR-022](./ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) preserves equal **ordinary operational** `Owner` capabilities while assigning ownership-membership **governance** authority exclusively to the designated Founding Owner (and controlled `PlatformAdmin` operations). Implementation is not yet authorized.

**Status:** Accepted — Owner Approved (`Option A`, `2026-12-26`)  
**Date:** `2026-12-26`  
**Owner / Approver:** Project Owner  
**Supersedes (partial scope):** `RF-STORE-OWNERSHIP-01` Decision `D-01` (Primary Owner / Co-Owner hierarchy and `dbo.StoreOwnerships.PrimaryOwnerUserId` only).  
**Does NOT affect:** `Stage-2-Owner-Decisions.md` `D-01` (Rate Limiting Architecture — completely unrelated identifier reuse), nor `RF-STORE-OWNERSHIP-01` decisions `D-02`, `D-03`, or `D-04`.

## Context
During `RF-STORE-OWNERSHIP-01`, a design decision labeled `D-01` proposed introducing a `dbo.StoreOwnerships` aggregate containing a nullable `PrimaryOwnerUserId` column to represent a **Primary Owner vs Co-Owner** governance hierarchy (equal operational permissions, unequal ownership-management permissions).

An uncommitted implementation (`RF-STORE-OWNERSHIP-02` through `RF-STORE-OWNERSHIP-04`, 11 files) was drafted locally on branch `feature/store-ownership-governance` (HEAD `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5`). Source-wide inspection confirmed zero authorization, endpoint, policy, filter, or frontend dependencies on `PrimaryOwnerUserId`.

The Project Owner subsequently confirmed that RetailFlow's approved ownership model rejects any Primary Owner / Secondary Owner hierarchy in favor of equal `MerchantOwner` accounts within a store.

## Decision Drivers
- Match the approved equal multi-owner product model without introducing misleading or hierarchical schema artifacts.
- Preserve existing `StoreId`-based tenant isolation and independent personal user accounts.
- Avoid unnecessary migrations, backfill risk, rollback complexity (`THROW 51094`), and ongoing maintenance for an unused single-owner column.
- Preserve unrelated accepted decisions (`Stage-2-Owner-Decisions.md` `D-01`, `RF-STORE-OWNERSHIP-01` `D-02`/`D-03`/`D-04`, and committed Permission Gate work at `1207ed9`).

## Options Considered
1. **Option A — Remove `StoreOwnerships` / `PrimaryOwnerUserId` (Selected):** Retain the existing `AspNetUsers.StoreId` + `MerchantOwner` role representation; remove the 11 uncommitted `StoreOwnerships` files. Zero migration or hierarchy risk.
2. **Option B — Retain `StoreOwnerships` as non-authoritative metadata (Rejected):** Retains an unused composite FK, unfiltered index, backfill migration, and rollback guard while risking future accidental coupling to authorization.
3. **Option C — Introduce a multi-row ownership association table (Deferred / Out of Scope):** Unnecessary while each user belongs to a single `StoreId`. Multi-store-per-user accounts (`ADR-019` Model C) remain a separately scoped future architecture decision.

## Decision
1. Multiple independent `MerchantOwner` accounts may belong to the same `Store`.
2. All `MerchantOwner` accounts belonging to the same `Store` have **equal operational and ownership-management permissions**.
3. There is **no Primary Owner / Secondary Owner hierarchy**; no owner gains exclusive privileges from creation order or provisioning sequence.
4. No `PrimaryOwnerUserId` column, `dbo.StoreOwnerships` table, or equivalent primary-owner hierarchy artifact is required.
5. The existing `AspNetUsers.StoreId` + `MerchantOwner` role model (`FK_AspNetUsers_Stores_StoreId`) remains the current ownership representation.
6. `StoreId`-based tenant isolation remains mandatory across all authentication, authorization, and persistence boundaries.
7. No Store employee/staff roles are introduced at this stage.
8. Ownership is never inferred from MFA status, account lockout, email confirmation, or account age.

## Supersession Scope
- **Superseded:** Only the Primary Owner / Co-Owner hierarchy and `dbo.StoreOwnerships.PrimaryOwnerUserId` design proposed in `RF-STORE-OWNERSHIP-01` Decision `D-01` (preserved intact as historical record in the Desktop governance package).
- **Unchanged:**
  - `Stage-2-Owner-Decisions.md` `D-01` (Rate Limiting Architecture).
  - `RF-STORE-OWNERSHIP-01` `D-02` (fresh TOTP requirement where applicable), `D-03` (`PlatformAdmin` single comprehensive platform role / `410 Gone` for scoped role mutation), and `D-04` (reuse `dbo.PlatformAuditLogs`, protected by committed Permission Gate `1207ed9`).
  - Accepted `ADR-019` Model C target architecture (separate future implementation scope).

## Consequences & Risks
- **Positive:** Removes 11 unnecessary files, eliminates a misleading single-owner schema artifact, avoids production migration/backfill risk, and aligns the repository with equal multi-owner semantics.
- **Neutral / Preserved:** Runtime authorization continues to rely on `MerchantOwner` + `StoreId`.
- **Future Scope:** Multi-store user memberships, Store staff/employee roles, or any future governance hierarchy require a new ADR and explicit Project Owner approval.
- **Risk Note:** Earlier local test runs (`21/21` on `StoreOwnershipsMigrationAndBackfillTests`) verified only the now-removed implementation and do **not** serve as verification of this retained architecture.

## Evidence & Verification
- `CODE:` `src/RetailFlow.Infrastructure/Identity/RetailFlowIdentityUser.cs` (`StoreId` tenancy), `src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs` (`FK_AspNetUsers_Stores_StoreId`), `src/RetailFlow.Domain/Identity/AppUser.cs` (`IdentityRoleNames.MerchantOwner`).
- `ARCHIVE:` Archived diff of removed 11 files preserved at `C:\Users\ayhm3\OneDrive\Desktop\RetailFlow-Store-Ownership-Governance\RF-STORE-OWNERSHIP-04-final-11-files.diff` (SHA-256 `A66D40B7ABD2B57EAD6E90BA9B6C8BFB3D0D6C31490844F0B6E3E3361E80B1A2`).
- `REMOVAL:` 6 tracked files restored individually via `git restore -- <file>`; 5 untracked files deleted individually via `Remove-Item -LiteralPath`; zero broad reset/clean commands used.
