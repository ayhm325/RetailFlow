# Public Order Tracking API

## Request

`POST /api/stores/{slug}/orders/track`

```json
{
  "orderNumber": "RF-YYYYMMDD-XXXXXXXX",
  "phoneNumber": "0791234567"
}
```

The storefront collects the contact phone at checkout and stores it on the order. The tracking request must provide that same phone. Jordan local mobile numbers (`07...`) and international `+962 7...` input are normalized before comparison.

## Security properties

- Store resolution is performed before querying by the route's store slug.
- Rate limiting applies per store and client IP, including malformed attempts.
- Responses are marked `no-store`.
- Missing order and phone mismatch both return `404`, avoiding an order-number existence oracle.
- Phone comparison is constant-time after normalization.
- The response is deliberately limited to status, fulfillment mode, payment status, currency/total, timestamp, status history, and delivery attempt states. It does not contain customer identity, phone, delivery address, item names, or internal failure notes.

## Lifecycle mapping

The endpoint is read-only. It does not advance the order. Merchant operations remain responsible for `Confirm`, `Preparing`, `OutForDelivery`/`ReadyForPickup`, `Delivered`/`PickedUp`, and subsequent COD collection. COD collection constraints remain unchanged: collection occurs only after delivery/pickup.

## Database

Migration: `20261209233500_AddOrderCustomerPhoneForPublicTracking`. It adds nullable `Orders.CustomerPhone` (`nvarchar(24)`). Nullable preserves compatibility with legacy orders; new storefront checkout always collects the phone.
