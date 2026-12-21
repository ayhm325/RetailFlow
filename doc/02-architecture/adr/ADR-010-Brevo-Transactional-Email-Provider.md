# ADR-010 — Brevo as Initial Managed Transactional Email Provider

- **Status:** Accepted for initial integration; production activation pending account and domain configuration.
- **Decision date:** 2026-12-16
- **Related decisions:** `D-03`, `D-06`
- **Related architecture:** `ADR-008`, `ADR-009`
- **Scope:** RetailFlow Infrastructure email transport only.

## Context

RetailFlow already persists password-reset, email-confirmation, security-notification, and merchant-invitation work through `EmailOutbox`. Delivery is abstracted by `IRetailFlowEmailSender`, but the current production transport is the generic SMTP implementation. The project needs a managed transactional provider without moving provider concerns into Application or Domain, and without bypassing the durable outbox.

## Decision

1. Select **Brevo Transactional Email API v3** as the initial managed provider for RetailFlow.
2. Call `POST https://api.brevo.com/v3/smtp/email` over HTTPS using the Brevo API key in the `api-key` request header.
3. Keep provider-specific code inside `RetailFlow.Infrastructure` and behind the existing `IRetailFlowEmailSender` contract.
4. Keep `EmailOutbox`, cooldown reservations, worker-time token generation, retry scheduling, claim fencing, and Dead Letter behavior unchanged.
5. Retain SMTP as an explicitly selectable transport for local Mailpit/SMTP development and compatibility. The `Email:Provider` setting selects `Brevo` or `Smtp`; its default remains `Smtp` so existing environments do not silently change provider.
6. Use `Email:BrevoApiKey` as a secret configuration value. Never commit it, include it in exceptions, or write it to logs. The sender address must be registered and verified with Brevo.
7. Pass the stable `EmailOutboxMessages.Id` as Brevo's `headers.idempotencyKey` on outbox-backed sends. This value is a UUID and remains unchanged across retries of the same outbox message.
8. Treat Brevo's documented `duplicate_parameter` response for a reused idempotency key as evidence that the original request was already accepted; complete the outbox message rather than sending a second copy.
9. Classify provider HTTP failures for outbox handling:
   - `408`, `429`, and `5xx`: transient; retry using the existing outbox schedule.
   - Other `4xx`: permanent configuration/request rejection; dead-letter rather than repeatedly retrying an unchanged request.
   - Network failures without an HTTP response: transient under the existing retry policy.
10. A successful provider API response means **accepted by Brevo**, not confirmed delivered to the recipient's Inbox. Brevo idempotency is provider-scoped and has a finite 30-minute TTL; it reduces duplicate sends but does not create an end-to-end exactly-once guarantee.

## Consequences

- No Brevo SDK or new package dependency is required; the implementation uses the .NET `HttpClient`.
- Application and Domain contracts remain provider-neutral.
- SMTP remains available for local Mailpit testing; no API key is required in Development when Brevo is not selected.
- Production startup fails closed when `Email:Provider=Brevo` is selected but the API key, valid sender address, or HTTPS `PublicBaseUrl` is missing.
- Brevo plan quotas, throttling, sender verification, DNS authentication, deliverability, and account status remain operational dependencies. The application must not assume that a free-tier quota is unlimited or permanently unchanged.

## Explicitly Not Included

This decision does **not** mark the entire email-delivery lifecycle as production-complete. The following remain separate work:

- Authenticated Brevo event webhooks for `hard_bounce`, `spam`, `blocked`, and `unsubscribed` + durable `dbo.EmailSuppressions` (`HMAC-SHA256`) are implemented in the follow-up addendum [ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md](./ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md) (`Proposed`, formerly `ADR-011`); production webhook URL registration, WAF IP allowlist (`1.179.112.0/20`, `172.246.240.0/20`), and secret provisioning remain operational activation steps.
- Operational dashboards/alerts for quota consumption, provider health, sender reputation, and dead-letter growth.
- Final legal/privacy review of the provider's data-processing terms, sub-processors, processing locations, international transfers, retention, and Jordanian PDPL obligations.
- Production DNS work: SPF, DKIM, and DMARC using the exact records generated for the verified sending domain.

## Required Production Configuration

Configure these outside source control:

- `Email:Provider=Brevo`
- `Email:BrevoApiKey=<secret>`
- `Email:FromAddress=<verified-sender-address>`
- `Email:FromName=RetailFlow`
- `Email:PublicBaseUrl=https://<public-retailflow-host>`

See [Brevo-Transactional-Email-Setup.md](../../08-operations/Brevo-Transactional-Email-Setup.md).

## Rollback

Set `Email:Provider=Smtp` and provide the existing SMTP settings. No Application/Domain contract, database schema, or outbox migration is required to switch transports.
