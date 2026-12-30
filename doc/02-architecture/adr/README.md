# Architecture Decision Records (ADR)

## ملاحظة حول حالات القرارات

تضم هذه الحزمة قرارات مالك معتمدة، وقرارات تقنية مقترحة، وسجلات تاريخية مستنتجة من التنفيذ. **حالة كل ADR داخل ملفه هي المرجع الملزم**؛ لا يُعامل السجل المقترح أو المستنتج كقرار معتمد حتى يوافق عليه صاحب الصلاحية. لا تستنتج حالة موحدة لجميع السجلات من هذه الصفحة.

> **Current ADR-018 governance (`2026-12-27`):** [ADR-018](./ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) is **Accepted** by the Project Owner (amended in Decisions 6–12 by accepted [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md)). `M0-OP4` is **CLOSED** ([M0-OP4-Final-Acceptance-Readiness.md](../../00-governance/M0-OP4-Final-Acceptance-Readiness.md)); `M0=HOLD`, `M1=BLOCKED`, and `PRODUCTION_READINESS=BLOCKED`.

## القائمة

| ID | الموضوع | الحالة الحالية في الوثيقة |
|---|---|---|
| [ADR-001](./ADR-001-Layered-Product-Host.md) | Layered Product Host | Inferred from solution references — Needs Approval |
| [ADR-002](./ADR-002-SQL-Server-and-EF-Core.md) | SQL Server + EF Core | Inferred from provider and DbContext — Needs Approval |
| [ADR-003](./ADR-003-Store-Scoped-Tenancy.md) | Store-scoped tenancy | Inferred from route scope and data model — Needs Approval |
| [ADR-004](./ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md) | Cookie auth + server-side session tickets | Updated by ADR-006 & reconciled with `SqlSessionTicketStore` |
| [ADR-005](./ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md) | Checkout idempotency + stock reservation | Inferred from code — Reconciled with lease/cart-hash/worker |
| [ADR-006](./ADR-006-ASP.NET-Core-Identity-Adoption.md) | ASP.NET Core Identity adoption | Owner Decision Implemented — Pending Final Sign-off |
| [ADR-007](./ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md) | Commercial MVP scope, Same-Origin React target & COD | Accepted (2026-11-26) |
| [ADR-008](./ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md) | SQL-backed email cooldown & atomic recipient reservation | Owner Decision Implemented — Pending Final Sign-off |
| [ADR-009](./ADR-009-Durable-SQL-Email-Outbox.md) | Durable SQL-backed transactional email outbox (F-06 & F06-OPS-01) | Accepted (2026-11-29) — Independently Reviewed & Approved for Integration |
| [ADR-010](./ADR-010-Brevo-Transactional-Email-Provider.md) | Brevo transactional email provider integration | Accepted for initial integration; production activation pending |
| [ADR-011](./ADR-011-Electronics-Storefront-Template.md) | Electronics storefront template (initial starter template only) | Accepted (2026-12-09) — clarified `2026-12-22`: platform is multi-vertical (mini-Shopify) |
| [ADR-012](./ADR-012-API-Versioning-and-OpenAPI-Contract-Gate.md) | API versioning & OpenAPI contract gate | Proposed — contract gate tests implemented |
| [ADR-013](./ADR-013-Per-Item-Stock-Count-Lock-and-Observation.md) | Per-item stock count lock and observation | Accepted (2026-12-17) — Implemented & verified in `StockCountService` |
| [ADR-014](./ADR-014-Permanent-Completed-Checkout-Idempotency.md) | Permanent completed checkout idempotency | **Accepted — Owner-Directed Decision (2026-12-20); partially supersedes `AUD-004`/`ADR-005` completed-key reclaim** |
| [ADR-015](./ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md) | Same-origin SPA custom-header CSRF amendment (amends ADR-007) | Proposed — owner review required *(renumbered from duplicate `ADR-010`)* |
| [ADR-016](./ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md) | Brevo suppression webhook & `dbo.EmailSuppressions` addendum | Proposed — owner review required *(renumbered from duplicate `ADR-011`; complements `ADR-010`)* |
| [ADR-017](./ADR-017-HIBP-Circuit-Breaker.md) | HIBP password screening circuit breaker | Proposed — owner review required *(renumbered from duplicate `ADR-013`)* |
| [ADR-018](./ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) | Multi-vertical commerce core and catalog architecture | **Accepted — Owner Approved (`2026-12-27`; `M0-OP4` closed; amended in D6–D12 by `ADR-019`)** |
| [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md) | Model C multi-tenant, catalog, pricing, and membership amendment *(partially amends `ADR-018` Decisions 6–12)* | **Accepted — Owner Approved (`2026-12-24`); `ADR-018-F-01` closed** |
| [ADR-020](./ADR-020-Equal-Store-Ownership-Model.md) | Equal store ownership model *(supersedes `RF-STORE-OWNERSHIP-01` `D-01` Primary Owner / Co-Owner hierarchy only)* | **Accepted — Owner Approved (`Option A`, `2026-12-26`)** |
| [ADR-021](./ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md) | Merchant ownership lifecycle, last-owner protection, suspension kind, Fresh TOTP scope & legacy route retirement | **Accepted — Owner Approved (`2026-12-26`)** |
| [ADR-022](./ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) | Founding Owner (`Prime Owner` alias) & **4-level target model** (`Platform Admin → Founding Owner → StoreManager → StoreStaff`; `Additional Owner` retired in `2026-12-30` amendment; see [Store Management Policy](../../00-governance/MerchantAccount-Ownership-and-Store-Management-Governance.md)) | **Accepted — Owner Approved (`2026-12-29`, amended `2026-12-30`); Phase 2.2/2.3 implemented, `PlatformAdmin` FO endpoints deferred** |
| [ADR-023](./ADR-023-F01-Service-Layer-Actor-Authorization-and-Governance-Boundaries.md) | F-01 service-layer actor authorization boundary & governance boundaries (`OD-1`–`OD-4` Accepted `2026-12-30`; `OD-5` Pending) | **Partially Accepted — `OD-1`–`OD-4` Accepted (`2026-12-30`), `OD-5` Pending Owner Decision** |
| [ADR-024](./ADR-024-Identity-Exclusivity-and-Four-Portal-Separation.md) | Identity exclusivity (`5` categories) and four-portal separation (`I-01`–`I-08`; draft only, no implementation authorized) | **Proposed — Pending Owner Approval (`OD-PORTAL-01`..`05` Open)** |
| [ADR-FE-001](./ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md) | React application boundary and same-origin hosting | **Accepted — Owner Approved (2026-12-13); WP-HOST-01 implementation verified by post-sync CI and uploaded publish artifact** |
| [ADR-FE-002](./ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md) | API contract ownership and TypeScript generation | Proposed — owner review required |
| [ADR-FE-003](./ADR-FE-003-Browser-Session-and-CSRF-Integration.md) | Browser session and CSRF integration | Proposed — owner review required |
| [ADR-FE-004](./ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md) | Tenant context and client-cache isolation | Proposed — owner review required |
| [ADR-FE-005](./ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md) | Routing, error handling and SPA host contract | Proposed — owner review required |
| [ADR-FE-006](./ADR-FE-006-Frontend-CI-and-Quality-Gates.md) | Frontend CI and quality gates | Proposed — owner review required |

قالب إضافة قرار جديد: [`ADR-TEMPLATE.md`](./ADR-TEMPLATE.md).

## الربط مع قرارات مالك المنتج للمرحلة الثانية (`Stage-2-Owner-Decisions`)

تُستكمل قرارات البنية الأساسية (`ADR-001`–`ADR-013`) بسجل قرارات المرحلة الثانية في [`doc/06-security/Stage-2-Owner-Decisions.md`](../../06-security/Stage-2-Owner-Decisions.md)، حيث نُفذت الضوابط البرمجية التالية من `D-01`–`D-07` في Product Host بينما تبقى القرارات التشغيلية/المزودين/الاستضافة مفتوحة حتى جاهزية الإنتاج:

| Decision ID | الموضوع | الارتباط بـ ADRs | الحالة التنفيذية الحالية في الكود |
|---|---|---|---|
| `D-01` | Rate Limiting Architecture (Redis fail-closed + HMAC) | `ADR-001`, `ADR-004` | Implemented (`RedisAccountRateLimiter`, `RedisHttpPartitionRateLimiter`, Lua script, `503` fail-closed); إعدادات الإنتاج/WAF مؤجلة |
| `D-02` | Password Policy (`15..128` Runes, `NFC`, HIBP `k-Anonymity`) | `ADR-006` | Implemented (`RetailFlowPasswordValidator`, `HibpCompromisedPasswordChecker`, `5s` timeout) |
| `D-03` | Confirmed Email & Account Lifecycle | `ADR-006`, `ADR-008`, `ADR-009` | Implemented (`RequireConfirmedEmail = true`, `EmailOutbox`) |
| `D-04` | Public Registration Non-Disclosure (`200 OK`) | `ADR-006` | Implemented (`AuthEndpoints.RegisterCustomerAsync` -> `200 OK`) |
| `D-05` | MFA & Passkeys Direction | `ADR-006` | TOTP لـ `PlatformAdmin` و`MerchantOwner` منفذ ومفروض خارج `Development`؛ Passkeys/WebAuthn وCustomer MFA مؤجلة |
| `D-06` | Email Delivery Provider (`IRetailFlowEmailSender` / Outbox) | `ADR-008`, `ADR-009`, `ADR-010`, `ADR-011` | `EmailOutbox`, `SmtpEmailSender`, `BrevoEmailSender` وWebhook الحظر منفذة؛ تفعيل مفاتيح الإنتاج وDNS مؤجل |
| `D-07` | Production Infrastructure & SQL Server Security | `ADR-002`, `ADR-004` | `CorrelationIdMiddleware` و`EmailOutboxHealthCheck` وتدقيق التاجر منفذة؛ بنية الإنتاج/TDE/KMS مؤجلة |

## متى نضيف ADR؟

عند تغيير authentication/session, tenant isolation, persistence, transaction boundaries, API versioning, hosting, integrations, or deployment topology. كل ADR يجب أن يحتوي Context, Decision, Alternatives, Consequences, Risks, Evidence, Status.
