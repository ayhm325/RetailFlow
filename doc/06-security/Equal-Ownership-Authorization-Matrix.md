# Equal Ownership Model — Authorization Matrix (`RF-STORE-OWNERSHIP-05`)

**Task ID:** `RF-STORE-OWNERSHIP-05`  
**Source of Truth:** `src/RetailFlow.Api/Merchant/MerchantEndpoints*.cs`, `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs`, `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs:129-137`, `TenantClaimMatchEndpointFilter.cs:8-37`.

> Legend: **Allowed** = succeeds per policy · **Denied** = `401`/`403`/`404` · **N/A** = endpoint does not exist today · **Decision** = requires Product Owner decision under `ADR-020`.

| Operation | Unauth | Customer (Store A) | Owner A1 (Store A) | Owner A2 (Store A) | Owner B (Store B) | PlatformAdmin | Status / Notes |
|---|---|---|---|---|---|---|---|
| Read/Update Store Settings, Branding, Addresses, Badge/Inventory Policy, Fulfillment | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403 TENANT_MISMATCH`) | Denied (store policy) | Correct & equal |
| Read/Create/Update/Delete Categories, Brands, Delivery Zones | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Correct & equal |
| Read/Create/Update/Publish/Archive Products, Variants, Inventory, Images, Export CSV | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Correct & equal |
| Read/Manage Orders, Fulfillment, Delivery, COD Collect, Cancel | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Correct & equal |
| Saved Order Views (personal filter workspace) | Denied (`401`) | Denied (`403`) | Own views only | Own views only | Denied (`403`) | Denied | Expected personal scope |
| Notifications & Reports (sales/orders/inventory) | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Inbox read state personal |
| Finance Overview, Ledger Adjustments, Cash Reconciliation Sessions | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Correct & equal |
| Returns (approve/reject/receive/inspect/refund-cod) | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Correct & equal |
| Stock Count Sessions & Per-Item Leases | Denied (`401`) | Denied (`403`) | Allowed | Allowed | Denied (`403`) | Denied | Active lease locked per user (`ADR-013`) |
| Accept Merchant Invitation (`/api/stores/{slug}/auth/accept-invitation`) | Allowed (valid token) | Allowed (valid token) | N/A | N/A | Denied (wrong store token) | N/A | Correct |
| Invite / Resend / Revoke Co-Owner (Merchant-side) | N/A | N/A | **N/A** | **N/A** | N/A | Allowed (`/api/platform/...`) | **Decision required** |
| List Co-Owners / Deactivate / Reactivate Owner (Merchant-side) | N/A | N/A | **N/A** | **N/A** | N/A | Allowed (`/api/platform/...`) | **Decision required** |
| Delete / Close Store | N/A | N/A | **N/A** | **N/A** | N/A | **N/A** (only Suspend/Reject) | **Decision required** |
| Read / Export `PlatformAuditLogs` | Denied (`401`) | Denied (`403`) | Denied (`403`) | Denied (`403`) | Denied (`403`) | Allowed (`Export` requires `PlatformSecurity`) | Correct (`D-04`) |
| Legacy Direct Create Merchant Owner (`POST /api/platform/stores/{id}/merchant-owner`) | Denied | Denied | Denied | Denied | Denied | Non-Prod only (`410 Gone` in Prod) | Gap in non-Prod |
| Manage Store Status (Approve/Reject/Suspend/Reactivate) | Denied | Denied | Denied | Denied | Denied | Allowed | Correct |

*Note:* Every active merchant endpoint requires `role == MerchantOwner`, `mfa_enrolled == true`, and `amr == mfa` (when `PlatformSecurityOptions.RequireMerchantMfa` is true), plus `store_id` claim matching the resolved active store from `{slug}`.
