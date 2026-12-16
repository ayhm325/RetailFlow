# WP-MD-11 — Persistent Notification Center Implementation Record

- **Work Package:** `WP-MD-11` (`P1`, Dependencies: `WP-MD-00`, `DEC-014`)
- **Date:** `2026-12-16`
- **Decision Governance:** `DEC-014` remains `PENDING OWNER APPROVAL`; Option A (SQL Transactional Outbox + SQL In-App Inbox + Background Worker + Visibility-Aware Polling) is implemented as the MVP architecture baseline.

## 1. Database & Domain Model
- **Migration:** `src/RetailFlow.Infrastructure/Persistence/Migrations/*_AddMerchantNotifications.cs`
- **`dbo.MerchantNotificationOutboxMessages`:** `Id`, `StoreId` (FK `Stores`), `EventType`, `PayloadVersion`, `AggregateType`, `AggregateId`, `PayloadJson` (max 2000, no customer PII), `DeduplicationKey`, `Status` (`Pending`, `Processing`, `Completed`, `Cancelled`, `DeadLettered`), `CreatedAtUtc`, `NextAttemptAtUtc`, `AttemptCount`, `ClaimToken`, `LeaseExpiresAtUtc`, `CompletedAtUtc`, `DeadLetteredAtUtc`, `TerminalAtUtc`, `LastFailureCode`. Unique index `UX_MerchantNotificationOutbox_StoreId_DeduplicationKey`.
- **`dbo.MerchantNotifications`:** `Id`, `StoreId` (FK `Stores`), `RecipientUserId` (FK `Users`, server-derived active `MerchantOwner`), `OutboxEventId`, `EventType`, `Severity`, `ResourceType`, `ResourceId`, `TitleKey`, `BodyKey`, `DataJson`, `DeduplicationKey`, `CreatedAtUtc`, `ReadAtUtc`, `IsRead`. Unique index `UX_MerchantNotifications_StoreId_Recipient_DeduplicationKey` and unread query index `IX_MerchantNotifications_StoreId_Recipient_IsRead_CreatedAtUtc`.

## 2. Event Catalog (Atomic `RetailFlowDbContext` Transactions)
1. `NewOrderPlaced` (`CheckoutService`) — trigger: customer checkout creates order; payload: `orderNumber`, `total`, `currencyCode`; severity: `Info`.
2. `OrderCancelledByCustomer` (`OrderService.CancelByCustomerAsync`) — trigger: customer cancellation; payload: `orderNumber`; severity: `Warning`.
3. `DeliveryFailed` (`OrderService.AdvanceFulfillmentAsync`) — trigger: delivery attempt failure; payload: `orderNumber`, `failureReasonCode`, `hasPendingDisposition`; severity: `Critical`.
4. `CodPaymentCollected` (`OrderService.CollectCodPaymentAsync`) — trigger: COD payment collected; payload: `orderNumber`, `total`, `currencyCode`; severity: `Info`.
5. `OrderReservationExpired` (`OrderService.ReleaseExpiredReservationsAsync`) — trigger: pending order reservation sweep; payload: `orderNumber`; severity: `Warning`.

## 3. Worker & API Endpoints
- **Worker (`MerchantNotificationOutboxProcessor` + `MerchantNotificationOutboxBackgroundService`):** Reuses `EmailOutboxProcessor`'s `sp_getapplock` claim + lease recovery + exponential backoff (`MaxAttempts = 5`) + retention cleanup (`30` days), expanding events to active `MerchantOwner` accounts of the target `StoreId` with unique-constraint idempotency.
- **API (`/api/stores/{slug}/merchant/notifications*`):**
  - `GET /notifications?unreadOnly=&page=1&pageSize=20`
  - `GET /notifications/unread-count`
  - `POST /notifications/{notificationId:guid}/read`
  - `POST /notifications/read-all`
  - Protected by `MerchantOwner`, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, and `X-CSRF: 1`.

## 4. Frontend Notification Center
- `useMerchantNotifications.ts`: 30s polling while `document.visibilityState === 'visible'`, in-flight deduplication, stops on `401`/`403`, cleans up on unmount.
- `MerchantNotificationBell.tsx`: Header bell with `99+` unread badge, keyboard-accessible preview popover, mark-read + navigate, mark-all-read, and link to `/s/{slug}/merchant/notifications`.
- `MerchantNotificationsSection.tsx`: Full inbox page with All/Unread/Read tabs, pagination, empty/error/retry states, and full AR RTL / EN LTR support.
