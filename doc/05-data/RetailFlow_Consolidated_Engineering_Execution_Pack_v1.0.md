# RetailFlow — Consolidated Engineering & Execution Pack

> [!NOTE] Reconciled Status (2026-12-04)
> This historical consolidated execution pack (28 Nov 2026) is preserved for reference. Live schema and migration state on `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`, `21` migrations including `20261204191035_AddBackendIntegrityAndIndexes`) is documented in [Database-Architecture.md](./Database-Architecture.md), [Data-Dictionary.md](./Data-Dictionary.md), and [EF-Migrations.md](./EF-Migrations.md).

**Document ID:** `RETAILFLOW-MASTER-PACK-7.1`  
**Version:** `1.0`  
**Issued:** `28 November 2026`  
**Project:** `ayhm325/RetailFlow`  
**Repository:** `https://github.com/ayhm325/RetailFlow`  
**Local worktree:** `C:\Users\ayhm3\source\RetailFlow`  
**Reviewed baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`  
**Technology baseline:** `.NET 10 / ASP.NET Core Identity 10 / EF Core 10.0.15 / SQL Server`

> **Document status:** Historical consolidated reference pack (superseded for live execution status by [`Phase-7.1-Implementation-Readiness-Reviewed.md`](./Phase-7.1-Implementation-Readiness-Reviewed.md) and [`Production-Gaps-and-Decision-Backlog.md`](../10-open-items/Production-Gaps-and-Decision-Backlog.md)).
>
> **Historical authorization snapshot (28 Nov 2026):** At pack issuance, `WP-00 / Gate T0 ONLY` was authorized.
>
> **Current execution status (03 Dec 2026, `main` @ `4aa37dd`):** `WP-00`, `WP-01`, `WP-02`, `WP-03` (`M2`), `WP-04` (`M1`), `WP-05`, `WP-06B`, and `WP-05M` (`M3`, PR `#26`, CI Run `47085084388`) are **merged into `main` and CI-verified on SQL Server 2022**. `CART-INV-01` is closed with root-cause evidence (`xml_deadlock_report`), and `CART-FIX-01` is implemented locally and awaiting closure of independent review findings and SQL Server 2022 CI.
>
> **Target-Environment Deployment (`Gate E`):** `NOT APPROVED` for any target environment.

---

## 0. How this single pack is to be used

This file consolidates the database architecture, data dictionary, migration inventory, full Phase 7.0 referential-integrity audit, the complete reviewed Phase 7.1 execution plan, and the hardened WP-00 implementation specification.

**Use this file as the single attachment/reference bundle instead of sending the ten separate files from the latest upload.** Its controlling sections are:

| Part | Contents | Authority |
|---|---|---|
| Part I | Governance, authority, evidence rules, and current approval boundary | Governing instructions for using this pack |
| Part II.1–II.4 | Database architecture, data dictionary, migration inventory, full Phase 7.0 audit | Technical baseline and audit evidence; re-verify against current code before later implementation |
| Part III | Full Phase 7.1 Implementation Readiness & Execution Sequencing plan | Canonical implementation plan and independent gate map |
| Part IV | Full reviewed WP-00 SQL Integration Test Isolation specification | The only currently authorized implementation task |

### Precedence and conflict rules

1. **RetailFlow Engineering Methodology v1.1 remains the governing project methodology.** This pack applies it to the Phase 7.0 / Phase 7.1 scope; it does not repeal or weaken it.
2. **Part III is the sole controlling Phase 7.1 execution plan** included in this pack. Do not follow an older repository copy that omits WP-00 or carries the earlier 14 Checkout / 23 Migration split.
3. **Part IV is the sole controlling WP-00 implementation specification.** The earlier WP-00 prompt is superseded and must not be used.
4. Within the audit, **Section I of Part II.4 is the final consolidated engineering decision matrix**. Earlier candidate recommendations and historical sections remain for traceability only where marked superseded.
5. This pack does not convert a recommendation into an approved design, implementation, migration, or deployment. An approval gate only authorizes the scope explicitly listed for that gate.
6. If the actual local source, model, migrations, schema, package versions, tests, or CI differ from the reviewed baseline, the coding agent must report the exact drift and reconcile it before acting. Do not silently assume that an old report still matches the current worktree.

### Historical execution decision snapshot (28 Nov 2026 — Superseded by `Current approval ledger` below)

> **Historical note:** The bullets below record the original `28 Nov 2026` pack-issuance boundary (`WP-00 / Gate T0 ONLY`) and are superseded by the `Current approval ledger (Synced 2026-12-03)` immediately following them.

- At pack issuance (28 Nov 2026), the owner's instruction authorized **WP-00 / Gate T0 only**.
- At that stage, the coding agent was restricted to WP-00 test infrastructure and narrowly allowed CI configuration described in Part IV.
- WP-00 remained incomplete until its acceptance criteria and evidence report passed independent review.
- As of 28 Nov 2026, WP-01, WP-02, WP-03, WP-04, WP-05, WP-06B, WP-05M, migrations M1/M2/M3, target deployment, commit, push, PR, and merge were outside that initial authorization (subsequently authorized and merged per the ledger below; `Gate E` remains unapproved).
- No operation may touch the developer `RetailFlowProduct` database or any persistent/shared/production database.

### Current approval ledger (Synced 2026-12-03 with `Phase-7.1-Implementation-Readiness-Reviewed.md`)

| Gate / Work Package | Current status | What this means now |
|---|---|---|
| **Gate T0 / WP-00** | **Merged & CI Passed (`main`)** | Disposable SQL Server test isolation active (`RETAILFLOW_TEST_SQLSERVER_CONNECTION`). |
| **Gate A1–A4 / B / D** | **Approved & Merged (`WP-01`, `WP-02`, `WP-05`, `WP-06B`)** | Identity scope, role store, checkout transaction reordering, and distinct-key concurrency tests are merged into `main`. |
| **Gate C1 / WP-04 (`M1`)** | **Merged & CI Passed (`b524e2a`, PR `#19`)** | `FK_CartItems_Products_StoreId_ProductId` created and verified on disposable SQL Server. |
| **Gate C2 / WP-03 (`M2`)** | **Merged & CI Passed (`476ed12`, PR `#23`)** | `WP03_AddSessionAndUserForeignKeys` created and verified on disposable SQL Server. |
| **Gate C3 / WP-05M (`M3`)** | **Merged & CI Passed (`4aa37dd`, PR `#26`, CI `47085084388`)** | `FK_CheckoutRequests_Orders_StoreId_OrderId` created and verified on disposable SQL Server. |
| **CART-INV-01** | **Closed (Root cause proven)** | `xml_deadlock_report` confirmed `Carts -> CartItems` vs `CartItems -> Carts` AB-BA lock inversion (`1205`). |
| **CART-FIX-01** | **Implemented — Review & SQL Server 2022 CI pending** | Parent-first DML (`Carts` then `CartItems`) + guaranteed transaction cleanup + `commitConfirmed` guard + targeted `1205` retry; awaiting review sign-off and SQL Server 2022 CI. |
| **Gate E** | **Not approved; per-target approval required** | No persistent target database deployment is authorized. |

The approval ledger above supersedes the historical `28 Nov 2026` snapshot in lines 43–47 and Part III/IV where they state only `WP-00` was authorized. All `Gate E` target-deployment restrictions remain unchanged.

---

# PART I — Project Governance & Engineering Controls

## 1.1 Binding methodology

The project's governing methodology is **RetailFlow Engineering Methodology v1.1** (maintained separately as `RetailFlow Engineering Methodology v1.1.pdf`). It remains binding until the owner explicitly replaces it. The operational summary below is included so this pack remains usable as a single working reference; it is not a verbatim replacement of the full methodology PDF.

### Required engineering lifecycle

1. Confirm the latest commit, local worktree status, documentation, package versions, and exact baseline.
2. Inspect the actual source code and identify demonstrable gaps. Do not treat documentation or an agent's report as proof of implementation.
3. Build an engineering backlog ordered by severity, business impact, task tier, and dependencies.
4. Select one problem or one tightly related set of changes. Research official/version-matched documentation and relevant expert material; validate uncertain design points with a PoC where useful.
5. Define a precise implementation specification and acceptance criteria before editing.
6. Use TDD where applicable: establish RED evidence, implement the smallest safe change, prove the same test GREEN, then REFACTOR.
7. Run focused tests, relevant regression/security/concurrency checks, build/type checks, and observability checks appropriate to the task tier.
8. Independently review actual diffs, changed files, test output, database/migration effects, and risks.
9. Update documentation only within the authorized scope, and produce a closure report with evidence and exact commit/worktree identity.
10. Close the current work package before moving to the next one.

### Engineering success criteria

A feature is not complete merely because the normal path works. Evidence must cover expected failures, tenant isolation, data integrity, concurrency/failure behavior, observability, rollback/recovery, regression safety, and maintainability where relevant. Do not optimize for file count, test count, or commit count; optimize for reducing real product risk.

### Task-tier discipline

Choose the task tier by risk and impact, then apply proportional rigor. Identity, tenant isolation, SQL schema integrity, transaction/concurrency, and database migrations are high-risk work and require the deeper source review, SQL Server integration testing, explicit approval gates, migration safety, and independent evidence defined in Parts III and IV.

## 1.2 Evidence classification

Every substantive claim in an implementation or closure report must be classified as one of:

- **Verified Fact** — directly supported by source code, schema, test output, CI output, or reproducible evidence.
- **Recommendation** — an engineering direction not yet implemented or owner-approved.
- **Unverified Assumption** — a premise that still requires evidence.
- **Owner Decision** — an approval or choice that only the owner can make.

Do not describe planned tests as existing tests, test design as test success, zero rows as proof of data integrity, or a successful local build as proof of deployment readiness.

## 1.3 Source-of-truth hierarchy

For the current behavior and implementation status, prefer:

1. Actual current source code and dependency registrations.
2. EF Core model/configurations and model snapshot.
3. Actual migrations and target SQL Server schema/constraints/indexes.
4. Automated tests and their actual output.
5. CI workflow and actual run evidence.
6. Project documentation and audit reports.
7. Official framework/provider documentation for intended API behavior.
8. Expert opinion, used as supporting analysis rather than proof of this repository's behavior.

When these disagree, record the disagreement; do not silently rewrite one source to match another.

## 1.4 Approval and change boundaries

- Architecture approval does not imply implementation approval.
- Implementation approval does not imply migration approval.
- Migration preparation approval does not imply target deployment approval.
- Gate E is a separate approval for a named environment, exact binary, exact migration set, backup/restore evidence, prechecks, compatibility/drain plan, and rollback plan.
- No commit, push, PR, merge, deployment, production-source change, or persistent database mutation is implied unless explicitly authorized.
- Agent work is performed on the user's local worktree. Preserve existing uncommitted work and never reset, clean, stash, or overwrite it without explicit instruction.

## 1.5 Current project baseline facts

The reviewed baseline records:

- `.NET 10`, ASP.NET Core Identity 10, EF Core `10.0.15`, SQL Server.
- The Product Host uses a single SQL Server database selected by `ConnectionStringResolver`.
- The reviewed remote baseline is `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`; the local worktree must be checked again immediately before work.
- The local `RetailFlowProduct` database audited in Phase 7.0 was a development database on SQL Server instance `Ayhm` (`MSSQL17.MSSQLSERVER`).
- The audited Product database had no representative users or transaction rows. Zero diagnostic counts therefore do **not** establish historical or production data integrity.
- The database architecture and migration inventory below are audit-time snapshots, not substitutes for inspecting the current project files and the target schema.

---


## 1.6 Consolidation manifest — duplicate and superseded source files

The following files from the latest upload were compared by full-file SHA-256:

| Uploaded files | Result | Treatment in this pack |
|---|---|---|
| `Phase-7.1-Implementation-Readiness-Reviewed(3).md` | SHA-256 `f18d2ab622ffff68c7596c640f424c4f7c7ff2f1b9c51358c2a70b67bfb33939` | Included once in Part III |
| `Phase-7.1-Implementation-Readiness-Reviewed(1)(4).md` | Same SHA-256 as above | Exact duplicate; no separate copy needed |
| `Phase-7.1-Implementation-Readiness-Reviewed(2)(2).md` | Same SHA-256 as above | Exact duplicate; no separate copy needed |
| `Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2(2).md` | SHA-256 `cb5c27fe7300e360e134ef9483e9c2a54cff4a59ff9c3ea87e9612576b8a55ef` | Included once in Part IV |
| `Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2(1)(2).md` | Same SHA-256 as above | Exact duplicate; no separate copy needed |
| `Phase-7.1-WP-00-Implementation-Prompt(3).md` | Older 200-line prompt; lacks the v2 safety hardening | Superseded; not used as an execution instruction |
| `Database-Architecture(5).md` | Unique source | Included in Part II.1 |
| `Data-Dictionary(4).md` | Unique source | Included in Part II.2 |
| `EF-Migrations(4).md` | Unique source | Included in Part II.3 |
| `Relationship-Integrity-Audit(5).md` | Unique source | Included in Part II.4 |

The v2 WP-00 prompt adds mandatory use of a dedicated disposable SQL Server instance/container, rejects `AttachDBFilename`, `UserInstance=true`, and `FailoverPartner`, disables ambient auto-enlistment for DDL, tightens database ownership/cleanup, and records the stale-plan discrepancy. Those safety additions are retained in Part IV.

**Repository cleanup is separate:** this pack consolidates the supplied materials for reference and execution. It does not itself delete files from the local repository, rewrite repository paths, or authorize a documentation-cleanup commit. Before removing legacy repository files, first update any code/docs/CI references and obtain a separate documentation-scope decision.

---

# PART II.1 — Database Architecture

> **Consolidated from:** `Database-Architecture(5).md`.
> **Note:** Content preserved from the latest uploaded architecture document. Relative references to the separate audit file are redirected to Part II.4.

## معمارية قاعدة البيانات

### 1. التقنية والسياق

Product Host يستخدم EF Core SQL Server provider من package version `10.0.15` مع `RetailFlowDbContext`. جميع الجداول الأساسية موجودة في قاعدة بيانات واحدة يختارها `ConnectionStringResolver`، والاتصال runtime يعتمد على `RETAILFLOW_CONNECTION` أو `ConnectionStrings:RetailFlow`، مع fallback محلي في Development فقط.

### 2. الكيانات والجداول

```mermaid
erDiagram
  %% Physical Foreign Keys (28 enforced in SQL Server)
  Currencies ||--o{ StoreSettings : "FK_StoreSettings_Currencies_CurrencyCode"
  Currencies ||--o{ Orders : "FK_Orders_Currencies_CurrencyCode"
  Stores ||--o| StoreSettings : "FK_StoreSettings_Stores_StoreId"
  Stores ||--o{ Categories : "FK_Categories_Stores_StoreId"
  Stores ||--o{ Products : "FK_Products_Stores_StoreId"
  Stores ||--o{ DeliveryZones : "FK_DeliveryZones_Stores_StoreId"
  Stores ||--o{ Carts : "FK_Carts_Stores_StoreId"
  Stores ||--o{ CheckoutRequests : "FK_CheckoutRequests_Stores_StoreId"
  Stores ||--o{ Orders : "FK_Orders_Stores_StoreId"
  Categories ||--o{ Products : "FK_Products_Categories_StoreId_CategoryId"
  Products ||--o| InventoryItems : "FK_InventoryItems_Products_StoreId_ProductId"
  Products ||--o{ ProductImages : "FK_ProductImages_Products_StoreId_ProductId"
  Products ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Products_StoreId_ProductId"
  Carts ||--o{ CartItems : "FK_CartItems_Carts_StoreId_CartId (Cascade)"
  Orders ||--o{ OrderItems : "FK_OrderItems_Orders_StoreId_OrderId"
  Orders ||--o{ OrderStatusHistories : "FK_OrderStatusHistories_Orders_StoreId_OrderId"
  Orders ||--o{ FulfillmentAttempts : "FK_FulfillmentAttempts_Orders_StoreId_OrderId"
  Orders ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_Orders_StoreId_OrderId"
  OrderItems ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_OrderItems"
  OrderItems ||--o{ InventoryAdjustments : "FK_InventoryAdjustments_OrderItems"
  FulfillmentAttempts ||--o{ FulfillmentAttemptItems : "FK_FulfillmentAttemptItems_FulfillmentAttempts"
  FulfillmentAttemptItems |o--o{ InventoryAdjustments : "FK_InventoryAdjustments_FulfillmentAttemptItems (nullable)"
  AspNetUsers ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetUserRoles : "FK_AspNetUserRoles_AspNetRoles_RoleId (Cascade)"
  AspNetUsers ||--o{ AspNetUserClaims : "FK_AspNetUserClaims_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserLogins : "FK_AspNetUserLogins_AspNetUsers_UserId (Cascade)"
  AspNetUsers ||--o{ AspNetUserTokens : "FK_AspNetUserTokens_AspNetUsers_UserId (Cascade)"
  AspNetRoles ||--o{ AspNetRoleClaims : "FK_AspNetRoleClaims_AspNetRoles_RoleId (Cascade)"

  %% Selected Logical & Historical References (no physical FK; not exhaustive — see Part II.4 — Phase 7.0 Relationship & Referential Integrity Audit in this pack)
  Stores |o..o{ AspNetUsers : "logical StoreId (nullable: PlatformAdmin)"
  Stores |o..o{ SessionTickets : "logical StoreId (nullable: PlatformAdmin)"
  AspNetUsers ||..o{ SessionTickets : "logical UserId"
  Products ||..o{ CartItems : "logical (StoreId, ProductId)"
  AspNetUsers ||..o{ Carts : "logical CustomerId"
  AspNetUsers ||..o{ CheckoutRequests : "logical CustomerId"
  Orders |o..o{ CheckoutRequests : "logical (StoreId, OrderId) (nullable)"
  AspNetUsers ||..o{ Orders : "historical CustomerId"
  DeliveryZones |o..o{ Orders : "historical DeliveryZoneId (nullable)"

  %% Standalone Infrastructure Tables (no FKs)
  DataProtectionKeys {
    int Id PK
    nvarchar FriendlyName
    nvarchar Xml
  }
```

> **ملاحظة التدقيق (Phase 7.0 / 7.0.1):** الخطوط المتصلة (`||--o{`, `||--o|`, `|o--o{`) تمثل **Physical Foreign Keys** الفعلية في SQL Server (`28` قيداً)، بينما الخطوط المتقطعة (`||..o{`, `|o..o{`) تمثل **Selected Logical & Historical References** بدون FK في قاعدة البيانات (وليست قائمة شاملة لكل المراجع التاريخية مثل `ActorUserId` و`ResolvedByUserId` و`OrderItem.ProductId`). جدول `DataProtectionKeys` مستقل تماماً ولا يحتوي على أي self-referencing FK. راجع [Phase 7.0 Relationship & Referential Integrity Audit](#ii4-phase-70-database-relationship--referential-integrity-audit) للتصنيف الكامل لكل علاقة.

### 3. Tenant isolation في البيانات

تستخدم عدة كيانات Alternate Key مركباً مثل `(StoreId, Id)`، وتستخدم العلاقات من النوع `(StoreId, ProductId)` أو `(StoreId, OrderId)` لضمان أن child record لا يرتبط بكيان من متجر آخر. كما توجد unique indexes مثل:

- `UX_Stores_Slug`
- `UX_StoreSettings_StoreId`
- `UX_Categories_StoreId_Slug`
- `UX_Products_StoreId_Sku` (filtered على SKU غير null)
- `UX_InventoryItems_StoreId_ProductId`
- `UX_DeliveryZones_StoreId_NormalizedName`
- `UX_Carts_StoreId_CustomerId`
- `UX_CartItems_StoreId_CartId_ProductId`
- `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey`
- `UX_Orders_StoreId_OrderNumber`

### 4. أنواع الضبط في SQL

- Check constraints لحالة Store/Order/Product وبعض القيم غير السالبة والكميات.
- `decimal(19,4)` للأسعار والإجماليات ورسوم التوصيل.
- `datetimeoffset(3)` أو precision 3 للتواريخ الزمنية في أغلب الجداول.
- SQL Server `rowversion` على `InventoryItem`, `Order`, `Cart`, `CartItem`, و`FulfillmentAttemptItem` (Shadow Property في EF configurations).
- `Restrict` delete behavior في علاقات أساسية لتجنب الحذف المتسلسل غير المقصود.

### 5. Concurrency

`InventoryItem.RowVersion` و`Order.RowVersion` معرفان كـ rowversion tokens. EF Core يستخدم optimistic concurrency؛ عند تحديث متزامن قد يظهر `DbUpdateConcurrencyException`. على التطبيق تحديد سياسة إعادة محاولة/إرجاع Conflict واضحة. مجرد إعداد RowVersion لا يثبت أن كل مسار يلتقط التعارض ويعالجه بشكل صحيح.

### 6. Transaction boundaries

EF Core يلف التغييرات داخل SaveChanges واحدة بtransaction عند استخدام provider علائقي. لكن العمليات التي تنفذ عدة SaveChanges أو عدة contexts ليست تلقائياً معاملة واحدة.

في `CheckoutService`:
- claim الأول (`CheckoutRequest`) يُحفظ في `SaveChangesAsync` أولى مع `ClaimToken` و`LeaseExpiresAtUtc` (`60s`).
- ثم تُفتح معاملة `ReadCommitted` صريحة تُقرأ فيها البيانات وتُنفذ تغييرات المخزون والطلب والسلة واكتمال claim (مع التحقق من `ClaimToken` و`LeaseExpiresAtUtc`)، وتُحفظ وتُعتمد (`CommitAsync`) معاً.

العملية الثانية تُحفظ وتُعتمد ذرياً داخل `BeginTransactionAsync(IsolationLevel.ReadCommitted)`، لكن سجل claim الأول خارجها. لا تكتب في وصف النظام أن كامل checkout (من claim إلى order) transaction واحدة.

### 7. النسخ الاحتياطي والاستعادة

لا يوجد في شجرة الكود أو CI runbook مثبت للنسخ الاحتياطي/الاستعادة أو RPO/RTO. هذه مسؤولية تشغيلية مفتوحة، وليست وظيفة يثبتها EF migrations.

---

# PART II.2 — Data Dictionary

> **Consolidated from:** `Data-Dictionary(4).md`.
> **Note:** Logical summary only; it is not a full DDL specification or a replacement for the EF model snapshot.

## قاموس البيانات

هذا قاموس منطقي مختصر (Logical Summary) للكيانات والحقول الرئيسية المستخرجة من Domain models وEF configurations وMigrations، وليس مرجع DDL كاملاً. للحصول على DDL النهائي استخدم migrations على قاعدة البيانات المقصودة، ولا تعتبر هذا الملف بديلاً عن schema snapshot.

| Table / Entity | الأعمدة الأساسية | ضوابط/ملاحظات |
|---|---|---|
| Currencies | Code, NumericCode, MinorUnit, IsActive | Code 3 أحرف A-Z؛ NumericCode 3 أرقام؛ MinorUnit 0..4؛ بيانات seed عبر CurrencyConfiguration |
| Stores | Id, Name, Slug, StoreType, Status, branding/contact, CreatedAtUtc | unique slug؛ StoreType/Status check constraints |
| StoreSettings | Id, StoreId, CurrencyCode, TimeZoneId, DeliveryEnabled, PickupEnabled, PublicAddress, FulfillmentAddress | unique StoreId؛ علاقة بالمتجر والعملة |
| Categories | Id, StoreId, Name, Slug, IsActive, SortOrder | alternate key (StoreId, Id)، unique slug per store |
| Products | Id, StoreId, CategoryId, Name, Description, Sku, Price, Status, CreatedAtUtc | alternate key (StoreId, Id)؛ price>=0؛ indexes للـ status/category/sort/price؛ unique SKU per store when present |
| ProductImages | Id, StoreId, ProductId, ImageUrl, AltText, SortOrder | ترتبط بالمنتج عبر StoreId+ProductId |
| InventoryItems | Id, StoreId, ProductId, OnHand, Reserved, RowVersion | OnHand>=0, Reserved>=0, Reserved<=OnHand؛ unique per store/product |
| DeliveryZones | Id, StoreId, Name, NormalizedName, FlatFee, IsEnabled, CreatedAtUtc | flat fee>=0؛ unique normalized name per store |
| AspNetUsers | Id, UserName, StoreId?, Email, NormalizedEmail, DisplayName, PasswordHash, SecurityStamp, LockoutEnd, AccessFailedCount, TwoFactorEnabled, MfaEnrollmentStatus, MfaPendingExpiresAtUtc, ProtectedPendingAuthenticatorKey, MfaFailedAttempts, MfaLockoutEndUtc, LastUsedTotpTimeStep, IsActive, CreatedAtUtc | ASP.NET Core Identity؛ `UserName` = `Id.ToString("N")`؛ فهارس تفرد للبريد ضمن `StoreId` أو المنصة (`StoreId IS NULL`) |
| AspNetRoles / AspNetUserRoles | Role Id/Name (`Customer`, `MerchantOwner`, `PlatformAdmin`) | ربط الأدوار عبر Identity مع `AspNetUserTokens` / `AspNetUserClaims` / `AspNetUserLogins` / `AspNetRoleClaims` |
| DataProtectionKeys | Id, FriendlyName, Xml | مفتاح تشفير ASP.NET Core Data Protection (`IDataProtectionKeyContext`) مشفرة في Production بشهادة X.509 |
| SessionTickets | Key, UserId, StoreId?, Value, ExpiresAtUtc, LastSeenAtUtc, CreatedAtUtc, AbsoluteExpiresAtUtc | Key primary key؛ indexes على ExpiresAtUtc وAbsoluteExpiresAtUtc؛ Value varbinary(max) |
| Carts | Id, StoreId, CustomerId, UpdatedAtUtc, RowVersion | unique StoreId+CustomerId؛ alternate key StoreId+Id؛ `rowversion` للتزامن التفاؤلي على مستوى Aggregate |
| CartItems | Id, StoreId, CartId, ProductId, Quantity, RowVersion | Quantity>0؛ unique StoreId+CartId+ProductId؛ `rowversion` للتزامن التفاؤلي |
| CheckoutRequests | Id, StoreId, CustomerId, IdempotencyKey, RequestHash, Status, ClaimToken, LeaseExpiresAtUtc, LastAttemptAtUtc, CompletedAtUtc, OrderId?, ResponseStatusCode?, CreatedAtUtc, ExpiresAtUtc | IdempotencyKey<=128؛ RequestHash char(64)؛ Lease 60s؛ Retention 24h؛ unique store/customer/key |
| Orders | Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, delivery info, timestamps, RowVersion | unique StoreId+OrderNumber؛ check enums/totals؛ alternate key StoreId+Id |
| OrderItems | Id, StoreId, OrderId, ProductId, ProductName, Sku, UnitPrice, Quantity, LineTotal, InventoryReservationStatus | quantity>0 والأسعار غير سالبة؛ `InventoryReservationStatus` IN (1..5)؛ `AK_OrderItems_StoreId_Id` و`AK_OrderItems_StoreId_OrderId_Id`؛ snapshot product fields |
| OrderStatusHistories | Id, StoreId, OrderId, ActorUserId?, ActorRole, from/to statuses, Note, OccurredAtUtc | سجل انتقالات مرتبط بالطلب عبر `FK_OrderStatusHistories_Orders_StoreId_OrderId` (`Restrict`) |
| FulfillmentAttempts | Id, StoreId, OrderId, AttemptNumber?, Status, IsActive, PreparedAtUtc, DispatchedAtUtc?, DeliveredAtUtc?, FailedAtUtc?, CancelledAtUtc?, FailureReasonCode?, FailureCategory?, FailureNote?, ResolvedAtUtc?, ResolvedByUserId?, ResolutionNote?, RetryIdempotencyKey?, RetryRequestHash? | PK `Id`; AK `AK_FulfillmentAttempts_StoreId_OrderId_Id`; FK `FK_FulfillmentAttempts_Orders_StoreId_OrderId` (`Restrict`); Filtered Unique Indexes: `UX_FulfillmentAttempts_StoreId_OrderId_Active` (`IsActive=1`), `UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber` (`1..3`), `UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey`; Check constraints للحالة والفئة |
| FulfillmentAttemptItems | Id, StoreId, OrderId, FulfillmentAttemptId, OrderItemId, ProductId, Quantity, ReturnDisposition, ReturnedAtUtc?, ResolvedAtUtc?, ResolvedByUserId?, ResolutionNote?, RowVersion | PK `Id`; AK `AK_FulfillmentAttemptItems_StoreId_Id`; `RowVersion` (Shadow Property, `rowversion`); FKs: `FK_FulfillmentAttemptItems_FulfillmentAttempts_StoreId_OrderId_FulfillmentAttemptId` (`Restrict`) و`FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId` (`Restrict`); Unique `UX_FulfillmentAttemptItems_Attempt_OrderItem`; `ProductId` و`ResolvedByUserId` مراجع تاريخية/تدقيقية |
| InventoryAdjustments | Id, StoreId, ProductId, OrderId, OrderItemId, FulfillmentAttemptItemId?, OperationType, OnHandDelta, ReservedDelta, ReasonCode?, ActorUserId, OccurredAtUtc, Note? | PK `Id`; `OperationType` IN (1, 2); `OnHandDelta < 0 AND ReservedDelta < 0 AND OnHandDelta = ReservedDelta`; FKs (`Restrict`): `Products(StoreId, Id)`, `Orders(StoreId, Id)`, `OrderItems(StoreId, OrderId, Id)`, وnullable `FulfillmentAttemptItems(StoreId, Id)`; Filtered Unique `UX_InventoryAdjustments_OrderItem_WriteOff` (`OperationType IN (1, 2)`)؛ `ActorUserId` مرجع تدقيقي |

### بيانات حساسة أو تشغيلية

- `AspNetUsers.PasswordHash` و`AspNetUserTokens.Value` (`AuthenticatorKey` المشفر ببادئة `dp:v1:`) و`ProtectedPendingAuthenticatorKey`: لا تسجلها في logs ولا expose في DTO.
- `SessionTickets.Value`: serialized AuthenticationTicket؛ عاملها كبيانات حساسة وقيّد الوصول إلى قاعدة البيانات والنسخ الاحتياطية.
- `StoreSettings.FulfillmentAddress`: موصوفة في domain بأنها داخلية ولا يجب إظهارها في responses العامة؛ اختبارات Public Store Identity تتأكد من عدم كشفها.
- `Orders.DeliveryAddress`: عنوان يقدمه العميل ويجب التعامل معه كبيانات شخصية/حساسة.

### مراجعات مطلوبة

تحقق من سياسة الاحتفاظ بالطلبات والجلسات وسجلات الحالة، ومن تشفير النسخ الاحتياطية، ومن صلاحيات DB users، ومن عدم إدخال PII في telemetry.

---

# PART II.3 — EF Core Migration Inventory

> **Consolidated from:** `EF-Migrations(4).md`.
> **Note:** Migration inventory observed in the uploaded file; verify current migration files and history before any migration work.

## EF Core Migrations

### تسلسل migrations المرصود

بحسب أسماء الملفات في `src/RetailFlow.Infrastructure/Persistence/Migrations/`:

| Migration | الغرض المرصود |
|---|---|
| `20261125123923_InitialCatalogSlice` | Currencies, Stores, StoreSettings, Categories, Products, InventoryItems, ProductImages + القيود والفهارس والبذور |
| `20261125130511_HardenCurrencyConstraints` | تشديد قيود العملة |
| `20261125232250_AddStoreBrandingAddressesAndDeliveryZones` | حقول branding/contact وعناوين StoreSettings وجدول DeliveryZones |
| `20261125234754_AddCartOrdersAndCheckoutIdempotency` | Cart/CartItems/CheckoutRequests/Orders/OrderItems/OrderStatusHistories |
| `20261125234930_AddIdentityAndSessionTickets` | AppUsers وSessionTickets |
| `20261126085623_AddDataProtectionKeys` | DataProtectionKeys (`IDataProtectionKeyContext`) |
| `20261126092137_AddCheckoutRequestLeaseAndRecoveryFields` | CheckoutRequests (`ClaimToken`, `LeaseExpiresAtUtc`, `LastAttemptAtUtc`, `CompletedAtUtc`) |
| `20261126094533_AdoptAspNetCoreIdentity` | تحويل `AppUsers` إلى `AspNetUsers` مع الحفاظ على `Guid` وبيانات المستخدمين، وإضافة `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` وتحويل الأدوار (`1/2/3`) |
| `20261126101201_AddIdentityMfaHardeningFields` | حقول حالة MFA في `AspNetUsers` (`MfaEnrollmentStatus`, `MfaPendingExpiresAtUtc`, `ProtectedPendingAuthenticatorKey`, `MfaFailedAttempts`, `MfaLockoutEndUtc`, `LastUsedTotpTimeStep`) |
| `20261126112151_AddCartAndCartItemRowVersion` | إضافة أعمدة `RowVersion` على `Carts` و`CartItems` للتزامن التفاؤلي |
| `20261126113905_AddSessionTicketAbsoluteLifetime` | إضافة `CreatedAtUtc` و`AbsoluteExpiresAtUtc` وفهرس انتهاء مطلق على `SessionTickets` |
| `20261127233914_AddFailedDeliveryLifecycleAndInventoryAudit` | إضافة `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments` وحقول `Order.Version`/`InventoryReservationStatus` |
| `20261128001900_AddFulfillmentAttemptItemConcurrencyToken` | إضافة عمود `RowVersion` (`rowversion`) إلى `FulfillmentAttemptItems` للتزامن التفاؤلي |

كل migration لها Designer file، ويوجد `RetailFlowDbContextModelSnapshot.cs`.

### تشغيل migrations

من جذر المستودع بعد ضبط الاتصال:

```bash
dotnet tool restore

dotnet ef migrations list \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext

dotnet ef database update \
  --project src/RetailFlow.Infrastructure \
  --startup-project src/RetailFlow.Api \
  --context RetailFlowDbContext
```

الأمر يفترض وجود `dotnet-ef` متاحاً محلياً/عبر tool manifest أو global tool متوافق. لا يوجد دليل على وجود tool manifest خاص بالمنتج في الشجرة؛ الـ CI يستعيد local tools من manifest تحت `experiments/IdentitySpike`، لذلك تحقق من إعداد dotnet-ef محلياً قبل نسخ الأمر كما هو.

### قواعد إدارة Migration

1. لا تعدّل migration مطبقة على بيئة مشتركة دون خطة تصحيح صريحة.
2. راجع SQL script الناتج قبل الإنتاج.
3. خذ backup وجرّب restore قبل ترقية schema ذات أثر كبير.
4. اجعل migration idempotency وdata backfill واضحين.
5. نفّذ integration tests على نسخة SQL Server مماثلة لبيئة التشغيل.
6. افحص lock duration والفهارس وأثر عمليات ALTER TABLE الكبيرة.
7. لا تستخدم `EnsureCreated` كبديل عن migrations في المسار الإنتاجي.
8. الجداول التي تحتوي Filtered Unique Indexes (`UX_FulfillmentAttempts_*`, `UX_InventoryAdjustments_OrderItem_WriteOff`, `UX_Products_StoreId_Sku` وغيرها) تتطلب `SET QUOTED_IDENTIFIER ON` على الجلسة: هذا مضمون افتراضياً عبر `Microsoft.Data.SqlClient` / `dotnet ef database update`، أما عند تشغيل سكريبتات SQL يدوياً عبر `sqlcmd` فيجب تمرير الراية `-I`.

### نقطة تشغيلية

الـ CI يطبق migrations على SQL Server مؤقت، لكن لا يثبت ذلك وجود migration deployment process لقاعدة بيانات إنتاج دائمة. يلزم توثيق release owner وapproval وrollback strategy.

---

# PART II.4 — Phase 7.0 Database Relationship & Referential Integrity Audit

> **Consolidated from:** `Relationship-Integrity-Audit(5).md`.
> **Note:** Full audit retained for traceability. Sections explicitly marked historical/superseded are not the final decision; Section I is the consolidated decision matrix.

## Phase 7.0 — Database Relationship & Referential Integrity Audit

- **Audit Status:** `Partially Verified — Design Review & Documentation Reconciliation Complete; Implementation Not Approved` *(Phase 7.0.6 consolidation applied; last technical review Phase 7.0.5)*
- **Task Tier:** Tier 2 — Engineering Audit (Read-Only)
- **Repository:** `ayhm325/RetailFlow`
- **Local Worktree:** `C:\Users\ayhm3\source\RetailFlow`
- **Branch / Baseline Commit:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956` (matches `origin/main`)
- **Database Audited:** `RetailFlowProduct` on local SQL Server `Ayhm` (`MSSQL17.MSSQLSERVER`, `Development`)
- **Framework:** .NET 10 / EF Core `10.0.15` / SQL Server

---

### 1. Scope and Baseline

This is a **read-only independent engineering audit** of all entity relationships, foreign keys, alternate keys, indexes, delete behaviors, tenant-isolation boundaries, and lifecycle semantics across the RetailFlow EF Core model and SQL Server physical schema.

- **Non-Scope / Strict Read-Only Compliance:** No production code, EF Core entity configurations, migrations, database schema, constraints, or data were modified. Only read-only metadata extraction, read-only SQL diagnostics, this audit report, and correction of the inaccurate ERD in `doc/05-data/Database-Architecture.md` were performed.
- **Baseline Verification:**
  - `git status --short --branch` → `## main...origin/main` (clean)
  - `HEAD` == `origin/main` == `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
  - `RetailFlowProduct` verified as local development database (`Server=.`, `MachineName=Ayhm`, Windows Integrated Auth).

---

### 2. Methodology and Sources

#### Official Microsoft Technical References
1. **EF Core — Foreign and Principal Keys** (`https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys`):
   - *EF Core behavior:* Alternate keys (`HasAlternateKey`) map to SQL Server `UNIQUE` constraints and allow composite tenant-scoped FKs such as `(StoreId, Id)`.
2. **EF Core — Relationships** (`https://learn.microsoft.com/en-us/ef/core/modeling/relationships`):
   - *EF Core behavior:* Conventions only discover relationships with navigation properties; unmapped `Guid` scalar properties (`StoreId`, `CustomerId`, `ProductId`, `OrderId`, `DeliveryZoneId`, `ActorUserId`, `ResolvedByUserId`) are **logical GUID references**, not FKs.
3. **EF Core — Cascade Delete** (`https://learn.microsoft.com/en-us/ef/core/saving/cascade-delete`):
   - *EF Core behavior:* Required FKs default to `DeleteBehavior.Cascade` unless overridden (e.g., `DeleteBehavior.Restrict`); SQL Server rejects schemas with multiple cascade paths (`Msg 1785`).
4. **SQL Server — Primary and Foreign Key Constraints** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints`):
   - *SQL Server behavior:* Foreign keys enforce referential integrity at commit/DML time (`NO_ACTION` / `CASCADE` / `SET_NULL`), and **SQL Server does not automatically create indexes on foreign key columns**.
5. **EF Core — Indexes** (`https://learn.microsoft.com/en-us/ef/core/modeling/indexes`):
   - *EF Core behavior:* EF Core creates non-unique indexes on FK columns by convention only when a relationship exists in the EF model; logical GUID references without EF relationships do not get automatic FK indexes.

---

### 3. EF Core Relationship Inventory

Extracted directly at runtime via `context.Model.GetEntityTypes()` and `GetForeignKeys()` against `RetailFlowDbContext` (`26` entity types, `28` foreign keys, `8` alternate keys, `0` shadow foreign keys, `1` shadow property `FulfillmentAttemptItem.RowVersion`).

| # | Principal | Dependent | FK Columns | Principal Key Columns | Required | Delete Behavior | Database FK |
|---|---|---|---|---|---|---|---|
| 1 | `AspNetRoles` | `AspNetRoleClaims` | `RoleId` | `Id` | Yes | `Cascade` | `FK_AspNetRoleClaims_AspNetRoles_RoleId` |
| 2 | `AspNetUsers` | `AspNetUserClaims` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserClaims_AspNetUsers_UserId` |
| 3 | `AspNetUsers` | `AspNetUserLogins` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserLogins_AspNetUsers_UserId` |
| 4 | `AspNetRoles` | `AspNetUserRoles` | `RoleId` | `Id` | Yes | `Cascade` | `FK_AspNetUserRoles_AspNetRoles_RoleId` |
| 5 | `AspNetUsers` | `AspNetUserRoles` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserRoles_AspNetUsers_UserId` |
| 6 | `AspNetUsers` | `AspNetUserTokens` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserTokens_AspNetUsers_UserId` |
| 7 | `Carts` | `CartItems` | `StoreId, CartId` | `StoreId, Id` (`AK_Carts_StoreId_Id`) | Yes | `Cascade` | `FK_CartItems_Carts_StoreId_CartId` |
| 8 | `Stores` | `Carts` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Carts_Stores_StoreId` |
| 9 | `Stores` | `Categories` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Categories_Stores_StoreId` |
| 10 | `Stores` | `CheckoutRequests` | `StoreId` | `Id` | Yes | `Restrict` | `FK_CheckoutRequests_Stores_StoreId` |
| 11 | `Stores` | `DeliveryZones` | `StoreId` | `Id` | Yes | `Restrict` | `FK_DeliveryZones_Stores_StoreId` |
| 12 | `FulfillmentAttempts` | `FulfillmentAttemptItems` | `StoreId, OrderId, FulfillmentAttemptId` | `StoreId, OrderId, Id` (`AK_FulfillmentAttempts_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttemptItems_FulfillmentAttempts_StoreId_OrderId_FulfillmentAttemptId` |
| 13 | `OrderItems` | `FulfillmentAttemptItems` | `StoreId, OrderId, OrderItemId` | `StoreId, OrderId, Id` (`AK_OrderItems_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId` |
| 14 | `Orders` | `FulfillmentAttempts` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttempts_Orders_StoreId_OrderId` |
| 15 | `FulfillmentAttemptItems` | `InventoryAdjustments` | `StoreId, FulfillmentAttemptItemId` | `StoreId, Id` (`AK_FulfillmentAttemptItems_StoreId_Id`) | No | `Restrict` | `FK_InventoryAdjustments_FulfillmentAttemptItems_StoreId_FulfillmentAttemptItemId` |
| 16 | `OrderItems` | `InventoryAdjustments` | `StoreId, OrderId, OrderItemId` | `StoreId, OrderId, Id` (`AK_OrderItems_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_OrderItems_StoreId_OrderItemId` |
| 17 | `Orders` | `InventoryAdjustments` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_Orders_StoreId_OrderId` |
| 18 | `Products` | `InventoryAdjustments` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_Products_StoreId_ProductId` |
| 19 | `Products` | `InventoryItems` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryItems_Products_StoreId_ProductId` |
| 20 | `Orders` | `OrderItems` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_OrderItems_Orders_StoreId_OrderId` |
| 21 | `Currencies` | `Orders` | `CurrencyCode` | `Code` | Yes | `Restrict` | `FK_Orders_Currencies_CurrencyCode` |
| 22 | `Stores` | `Orders` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Orders_Stores_StoreId` |
| 23 | `Orders` | `OrderStatusHistories` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_OrderStatusHistories_Orders_StoreId_OrderId` |
| 24 | `Products` | `ProductImages` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_ProductImages_Products_StoreId_ProductId` |
| 25 | `Categories` | `Products` | `StoreId, CategoryId` | `StoreId, Id` (`AK_Categories_StoreId_Id`) | Yes | `Restrict` | `FK_Products_Categories_StoreId_CategoryId` |
| 26 | `Stores` | `Products` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Products_Stores_StoreId` |
| 27 | `Currencies` | `StoreSettings` | `CurrencyCode` | `Code` | Yes | `Restrict` | `FK_StoreSettings_Currencies_CurrencyCode` |
| 28 | `Stores` | `StoreSettings` | `StoreId` | `Id` | Yes | `Restrict` | `FK_StoreSettings_Stores_StoreId` |

---

### 4. SQL Server Physical FK Inventory

Extracted from `sys.foreign_keys`, `sys.foreign_key_columns`, `sys.columns`, and `sys.key_constraints` on `RetailFlowProduct`:
- Total physical FKs: **28**
- `is_disabled = 0` on **all 28** FKs
- `is_not_trusted = 0` on **all 28** FKs
- `update_referential_action_desc = NO_ACTION` on **all 28** FKs
- `delete_referential_action_desc`: `CASCADE` on the 6 ASP.NET Identity FKs + `FK_CartItems_Carts_StoreId_CartId` (7 total); `NO_ACTION` (EF `Restrict`) on the remaining 21 domain FKs.

---

### 5. EF Model vs SQL Schema Comparison

- **1:1 Parity:** Every one of the **28** FKs in `RetailFlowDbContext` runtime metadata matches a physical FK in SQL Server `sys.foreign_keys` with identical column order, principal key, delete action, enabled (`0`), and trusted (`0`) state.
- **No Unreflected EF Relationships:** Zero EF relationships are missing from SQL Server, and zero SQL Server FKs are missing from the EF model.
- **Key/Index Observations:**
  - `OrderItems` defines two alternate keys (`AK_OrderItems_StoreId_Id` and `AK_OrderItems_StoreId_OrderId_Id`), where `AK_OrderItems_StoreId_Id` is currently unused by any FK (minor redundancy).
  - All 28 existing physical FKs have supporting indexes (via PK, AK, or dedicated non-unique/unique index).
  - **Missing Index on Logical Reference:** `SessionTickets.UserId` has no index (`SessionTickets` only has `PK_SessionTickets` on `Key`, `IX_SessionTickets_ExpiresAtUtc`, `IX_SessionTickets_AbsoluteExpiresAtUtc`), even though `AuthService` executes `Where(t => t.UserId == user.Id).ExecuteDeleteAsync(...)` on deactivation, password reset, and MFA changes (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:365-367, 435-437, 760, 817`).

---

### 6. Candidate Relationship Analysis *(Historical Findings — Superseded by Later Phases / Section I)*

> **Note:** This section preserves the initial Phase 7.0 analysis. For authoritative current decisions (including the rejection of Option 2 under EF Core 10 and Direction 2 selection), see **Section I — Final Consolidated Engineering Decision Matrix**.

#### A. Identity & Store
- **`AspNetUsers.StoreId -> Stores.Id` (Nullable):**
  - `PlatformAdmin` users have `StoreId = NULL`; `Customer` and `MerchantOwner` require `StoreId` (`RetailFlowIdentityUserConfiguration`, `UX_AspNetUsers_Platform_NormalizedEmail` filtered `StoreId IS NULL`, `UX_AspNetUsers_StoreId_NormalizedEmail` filtered `StoreId IS NOT NULL`).
  - `DeactivateUserAsync` (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:349-370`) sets `IsActive = false` and revokes `SessionTickets` rather than deleting the user. `ScopedUserStore.DeleteAsync` (`src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs:117-124`) exists only as a store override; no endpoint/service hard-deletes users.
  - **Assessment:** Optional FK `AspNetUsers.StoreId -> Stores.Id` with `DeleteBehavior.Restrict` is **safe and recommended** (`Category 1`) so non-null `StoreId` values can never reference a non-existent store while preserving `NULL` for `PlatformAdmin`.
- **`SessionTickets.UserId -> AspNetUsers.Id` & `SessionTickets.StoreId -> Stores.Id`:**
  - `SessionTickets` (`src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs:42-63`) are ephemeral auth tickets cleaned up by `MaintenanceBackgroundService` (`src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs:68-77`) and `AuthService`.
  - **Tenant Consistency & `Guid.Empty` Gap:**
    1. Having two separate FKs (`SessionTickets.UserId -> AspNetUsers.Id` and `SessionTickets.StoreId -> Stores.Id`) **does NOT guarantee** that `SessionTickets.StoreId` matches `AspNetUsers.StoreId` (e.g., a ticket could reference User A in Store 1 while storing `StoreId = Store 2`, or `StoreId = NULL`).
    2. In `SqlSessionTicketStore.StoreAsync` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:60-63`), if `ClaimTypes.NameIdentifier` is missing or unparseable, `userId` falls back to **`Guid.Empty`**, and `store_id` falls back to `null` (`RenewAsync` line `125` explicitly guards `existing.UserId != Guid.Empty`). Because `Guid.Empty` does not exist in `AspNetUsers`, adding `SessionTickets.UserId -> AspNetUsers.Id` without hardening `StoreAsync` would fail with SQL error `547` on any synthetic/invalid principal lacking a valid `NameIdentifier` GUID.
    3. **Composite FK `(StoreId, UserId)` vs `PlatformAdmin (StoreId = NULL)`:** Under SQL Server `MATCH SIMPLE` semantics, a composite FK `(StoreId, UserId) -> AspNetUsers(StoreId, Id)` **skips validation whenever any column in the FK is `NULL`**. Thus, when `SessionTickets.StoreId IS NULL` (normal for `PlatformAdmin`), SQL Server would not verify `UserId` existence or that the user's `AspNetUsers.StoreId` is also `NULL`.
  - **Candidate Alternatives (to be evaluated with Auth compatibility before choosing):**
    - *Option 1:* Single-column FK `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`, after hardening `StoreAsync` against `Guid.Empty`) + `IX_SessionTickets_UserId` + optional `SessionTickets.StoreId -> Stores.Id` (`NoAction`/`Restrict`) + **application-level invariant & integration tests** ensuring `SessionTickets.StoreId == AspNetUsers.StoreId`.
    - *Option 2:* `Option 1` **plus** composite FK `(StoreId, UserId) -> AspNetUsers(StoreId, Id)` (`NoAction`, requiring `AK_AspNetUsers_StoreId_Id`), which enforces `StoreId` consistency at DB level for all non-null store-scoped users while relying on `Option 1` + application invariant for `StoreId = NULL` (`PlatformAdmin`).

#### B. Cart & Product
- **`CartItems(StoreId, ProductId) -> Products(StoreId, Id)`:**
  - `Products` already defines `AK_Products_StoreId_Id` (`StoreId, Id`).
  - `MerchantCatalogService` (`src/RetailFlow.Infrastructure/Catalog/MerchantCatalogService.cs:177-193`) only supports `ArchiveProductAsync` (`ProductStatus.Archived`); there is **no product hard-delete** anywhere in the codebase.
  - `CartService.GetCartAsync` (`src/RetailFlow.Infrastructure/Orders/CartService.cs:59-68`) skips missing products and marks archived products `available = false`; `CartService.UpsertItemAsync` (`lines 96-108`) requires `Published` + active category.
  - **Cascade Path Correction (SQL Server Rules):** Earlier reasoning claimed `Products -> CartItems (Cascade)` would cause multiple cascade paths via `Stores -> Carts -> CartItems`. **That claim was incorrect:** both `Stores -> Carts` and `Stores -> Products` (and `Categories -> Products`) use `DeleteBehavior.Restrict` (`NO_ACTION`), so **only one** cascade path (`Carts -> CartItems`) reaches `CartItems` from `Stores` or `Products` — no SQL Server `Msg 1785` multiple-cascade-path conflict exists here.
  - **Assessment:** Composite FK `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` is **strongly recommended (`Category 1`)** with **`DeleteBehavior.Restrict`** — not because of multiple cascade paths, but due to **Product Lifecycle & Domain Policy**: products are archived rather than hard-deleted, `Restrict` matches RetailFlow's uniform domain aggregate policy, and `CartService` explicitly surfaces archived/unavailable products in carts rather than silently deleting `CartItems`.

#### C. Customer References
- **`Carts(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `Carts` are live, mutable customer state (`StoreId` + `CustomerId` non-null). Requires a unique index/AK on `AspNetUsers(StoreId, Id)` (`StoreId IS NOT NULL` or composite AK; since `StoreId` is nullable for `PlatformAdmin`, a SQL Server composite FK cannot target a filtered unique index and would require `AK_AspNetUsers_StoreId_Id` on `(StoreId, Id)`).
  - **Assessment:** `Category 2 — Logical Reference` (or `Category 1` only if `AK_AspNetUsers_StoreId_Id` is added and `PlatformAdmin` never owns a cart). Keep as `Category 2` unless user hard-delete/anonymization policy is finalized.
- **`CheckoutRequests(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `CheckoutRequests` are 24-hour idempotency records (`ExpiresAtUtc`). Same `AK_AspNetUsers_StoreId_Id` prerequisite.
  - **Assessment:** `Category 2 — Logical Reference` (validated by auth/store context at request boundary).
- **`Orders(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `Orders` are **permanent historical/financial records**. If a customer account is ever deleted or anonymized in the future, an enforced FK with `Restrict` would block account deletion, while `Cascade` would destroy financial/audit history.
  - **Assessment:** `Category 3 — Historical / Snapshot Reference` (or `Category 2` with explicit retention/anonymization policy). **Do NOT add a blocking FK** without an approved account-anonymization ADR.

#### D. Checkout Request
- **`CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)`:**
  - `CheckoutRequest.OrderId` is nullable (`NULL` during `InProgress` / `Failed`, populated on `Completed`). `MaintenanceBackgroundService` (`lines 110-160`) deletes expired `CheckoutRequests` after 24h without touching `Orders`.
  - **Critical Code-Path Discovery (`src/RetailFlow.Infrastructure/Orders/CheckoutService.cs:231-269`):** Inside the `ReadCommitted` transaction, `CheckoutService` runs `ExecuteUpdateAsync` to set `CheckoutRequests.OrderId = order.Id` at **lines 235-248 BEFORE** `SaveChangesAsync` inserts `order` into `Orders` at **line 267**!
  - **Assessment:** `Category 1 — FK Required` (`DeleteBehavior.Restrict`, optional `OrderId`), **GATED** on reordering `SaveChangesAsync()` (inserting `Order`) before `ExecuteUpdateAsync` (setting `CheckoutRequest.OrderId`) inside the same transaction; otherwise SQL Server will immediately fail checkout with FK error `547`.

#### E. Historical & Audit References
- `OrderItem.ProductId`: **Category 3 — Historical / Snapshot Reference** (`OrderItems` snapshots `ProductName`, `Sku`, `UnitPrice`, `LineTotal` at checkout).
- `Order.DeliveryZoneId`: **Category 3 — Historical / Snapshot Reference** (`Orders` snapshots `DeliveryZoneName`, `DeliveryFee` at checkout; nullable).
- `OrderStatusHistory.ActorUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `InventoryAdjustment.ActorUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, required).
- `FulfillmentAttempt.ResolvedByUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `FulfillmentAttemptItem.ResolvedByUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `FulfillmentAttemptItem.ProductId`: **Category 3 — Historical / Snapshot Reference** (already tenant-constrained to `OrderItems` via `FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId`).

#### F. DataProtectionKeys
- **`DataProtectionKeys`:** `Category 4 — Standalone Infrastructure Table`. Has **zero** foreign keys in EF Model, migrations, and SQL Server. The self-referencing relationship drawn in `doc/05-data/Database-Architecture.md` was documentation drift and has been corrected.

---

### 7. Orphan and Tenant Mismatch Query Results (`RetailFlowProduct`)

> **Important Qualification — Empty-Database Diagnostics Only:**
>
> `RetailFlowProduct` was freshly recreated in Phase 6.2 and contains **0 transactional rows** (only the 8 seeded `Currencies` rows). Therefore, the `0` orphan / `0` mismatch results below **do not prove historical or populated-data integrity**. Distinguish four separate verification levels:
> 1. **Schema-level evidence:** `sys.foreign_keys` (`is_disabled = 0`, `is_not_trusted = 0`) proves DB enforcement for the 28 existing FKs.
> 2. **Empty-database diagnostics:** The 14 anti-join queries below confirm the clean baseline state of `RetailFlowProduct` (`0` rows).
> 3. **Populated-data integrity verification:** *Not verified* (requires running these `NOT EXISTS` queries against a populated staging/production-like dataset).
> 4. **Regression tests proving rejection of invalid references:** Proposed per finding in Section 10; not yet implemented.

Executed read-only `SELECT` anti-join (`NOT EXISTS`) diagnostics on `RetailFlowProduct`:

| Check | Total Rows | Null Rows | Orphan / Cross-Tenant Mismatch Rows |
|---|---|---|---|
| `AspNetUsers -> Stores` | 0 | 0 | **0** |
| `SessionTickets -> AspNetUsers / Stores` | 0 | — | **0** (0 orphan users, 0 orphan stores, 0 store mismatches) |
| `CartItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `Carts -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `CheckoutRequests -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `CheckoutRequests -> Orders (StoreId, OrderId)` | 0 | 0 | **0** |
| `Orders -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `Orders -> DeliveryZones (StoreId, DeliveryZoneId)` | 0 | 0 | **0** |
| `OrderItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `FulfillmentAttemptItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `OrderStatusHistories -> AspNetUsers (ActorUserId)` | 0 | 0 | **0** |
| `InventoryAdjustments -> AspNetUsers (ActorUserId)` | 0 | — | **0** |
| `FulfillmentAttempts -> AspNetUsers (ResolvedByUserId)` | 0 | 0 | **0** |
| `FulfillmentAttemptItems -> AspNetUsers (ResolvedByUserId)` | 0 | 0 | **0** |

---

### 8. Delete Behavior Analysis

- **Store deletion:** Not supported; all store-owned tables use `DeleteBehavior.Restrict` (`NO_ACTION`) to prevent accidental multi-tenant data loss.
- **User deactivation vs deletion:** Users are soft-deactivated (`IsActive = false`, `SessionTickets` purged). Adding `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) is safe and aligns with all other `AspNetUser*` tables; `AspNetUsers.StoreId -> Stores.Id` must be `Restrict` to avoid multiple cascade paths.
- **Product archiving:** Products are archived (`ProductStatus.Archived`), never hard-deleted. `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` should use `Restrict` (not `Cascade`) to align with product archival semantics and avoid silent cart-item deletion — note that SQL Server would not hit a multiple-cascade-path error here because `Stores -> Carts` and `Stores -> Products` are both `Restrict` (`NO_ACTION`).
- **Checkout cleanup (`24h` retention):** `MaintenanceBackgroundService` deletes `CheckoutRequests` only; `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` with `Restrict` allows `CheckoutRequests` to be deleted freely without affecting `Orders`, while preventing an `Order` from being deleted while a live `CheckoutRequest` still references it.

---

### 9. Relationship Classification Matrix *(Historical Findings — Superseded by Section I)*

> **Note:** Initial Phase 7.0 classification; refer to **Section I — Final Consolidated Engineering Decision Matrix** for current approval and implementation status.

| Relationship / Column | Category | Rationale |
|---|---|---|
| All 28 existing physical FKs | **Category 1 — FK Required** | Enforced in both EF Core and SQL Server (`0` disabled, `0` untrusted). |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` | **Category 1 — FK Required** | Missing composite FK; prevents cross-tenant/orphan cart items (`Restrict`). |
| `AspNetUsers.StoreId -> Stores.Id` (nullable) | **Category 1 — FK Required** | Missing FK; prevents invalid non-null `StoreId` (`Restrict`). |
| `SessionTickets.UserId -> AspNetUsers.Id` (+ index) | **Category 1 — FK Required** | Missing FK & index; `AuthService` queries/deletes by `UserId` (`Cascade`). |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` | **Category 1 — FK Required (Gated)** | Missing composite FK (`Restrict`); requires reordering `SaveChangesAsync` before `ExecuteUpdateAsync` in `CheckoutService.cs:235-267`. |
| `Carts(StoreId, CustomerId) -> AspNetUsers` | **Category 2 — Logical Reference** | Enforced by auth/store context; FK requires `AK_AspNetUsers_StoreId_Id`. |
| `CheckoutRequests(StoreId, CustomerId) -> AspNetUsers` | **Category 2 — Logical Reference** | Enforced by auth/store context; 24h ephemeral record. |
| `Orders(StoreId, CustomerId) -> AspNetUsers` | **Category 3 — Historical / Snapshot** | Financial order history must survive potential user anonymization/deletion. |
| `OrderItem.ProductId`, `FulfillmentAttemptItem.ProductId` | **Category 3 — Historical / Snapshot** | Product name/SKU/price snapshotted on `OrderItems`. |
| `Order.DeliveryZoneId` | **Category 3 — Historical / Snapshot** | Zone name/fee snapshotted on `Orders`. |
| `*.ActorUserId`, `*.ResolvedByUserId` | **Category 3 — Historical / Snapshot** | Audit trail actor IDs. |
| `__EFMigrationsHistory`, `DataProtectionKeys` | **Category 4 — Standalone Infrastructure** | Independent infrastructure tables with zero FKs. |

---

### 10. Confirmed Findings

1. **Finding F-01 [Medium] — Missing Composite FK `CartItems(StoreId, ProductId) -> Products(StoreId, Id)`**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs:39-58` defines `UX_CartItems_StoreId_CartId_ProductId` but no FK to `Products(StoreId, Id)`.
   - **Impact:** Database does not prevent cross-tenant or non-existent `ProductId` insertion into `CartItems` outside `CartService`.
   - **Recommendation:** Add composite FK `(StoreId, ProductId) -> Products(AK_Products_StoreId_Id)` with `DeleteBehavior.Restrict` (grounded in product archival lifecycle and uniform domain `Restrict` policy; no multiple-cascade-path conflict exists because `Stores -> Carts` and `Stores -> Products` are `Restrict`).
   - **Regression Test:** Integration test attempting to insert `CartItem` with a `ProductId` from Store B under Store A's `StoreId` expects `DbUpdateException` (SQL `547`).

2. **Finding F-02 [Medium] — Missing FK & Supporting Index on `SessionTickets.UserId`, `Guid.Empty` Fallback, and Tenant Consistency**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs:9-63`; `src/RetailFlow.Infrastructure/Identity/AuthService.cs:365-367, 435-437`; `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:60-63, 125`.
   - **Impact:** `SessionTickets.Where(t => t.UserId == user.Id).ExecuteDeleteAsync()` performs a clustered index scan; non-null `AspNetUsers.StoreId` is not DB-verified against `Stores.Id`; `SqlSessionTicketStore.StoreAsync` falls back to `Guid.Empty` if `NameIdentifier` is invalid; and separate FKs (`UserId` + `StoreId`) do not enforce `SessionTickets.StoreId == AspNetUsers.StoreId` (while a composite FK `(StoreId, UserId)` is bypassed by SQL Server `MATCH SIMPLE` whenever `StoreId IS NULL` for `PlatformAdmin`).
   - **Recommendation:** Audit/harden `SqlSessionTicketStore.StoreAsync` against `Guid.Empty`, add `IX_SessionTickets_UserId` + FK `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`), add optional FK `AspNetUsers.StoreId -> Stores.Id` (`Restrict`), and evaluate Option 1 (separate FKs + application invariant) vs Option 2 (+ composite FK `(StoreId, UserId)` for non-null stores).
   - **Regression Test:** Integration tests verifying invalid `StoreId` on user creation fails with `547`, user deletion cascades `SessionTickets`, and cross-store `SessionTickets.StoreId` mismatch is rejected.

3. **Finding F-03 [Medium] — Missing Composite FK `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` & Execution-Order Coupling**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs:23-39`; `src/RetailFlow.Infrastructure/Orders/CheckoutService.cs:231-269`.
   - **Impact:** `CheckoutRequests.OrderId` is unverified at DB level; **however**, `CheckoutService.cs:235-248` updates `CheckoutRequests.OrderId = order.Id` *before* `SaveChangesAsync()` at line `267` inserts `order`, so adding the FK without reordering those two statements inside the transaction will break checkout (`547`).
   - **Recommendation & Acceptance Conditions for Future Implementation:**
     - `Order` insert (`SaveChangesAsync`) must precede `CheckoutRequest.OrderId` FK assignment (`ExecuteUpdateAsync`).
     - Both operations must remain within the same explicit `ReadCommitted` transaction (`BeginTransactionAsync`).
     - `fencedRows == 0` must rollback the `Order` insert, `InventoryItem` updates, and `CartItem` deletions.
     - Lease recovery and stale-claim behavior must remain unchanged.
     - Reconciliation behavior (`ReconcileInNewScopeAsync`) must remain unchanged.
     - Add composite FK `(StoreId, OrderId) -> Orders(AK_Orders_StoreId_Id)` with `DeleteBehavior.Restrict`.
   - **Regression Test:** Existing checkout, lease-recovery, and concurrency tests + DB constraint test rejecting invalid `(StoreId, OrderId)` on `CheckoutRequests`.

4. **Finding F-04 [Low] — Documentation Drift in `doc/05-data/Database-Architecture.md` ERD**
   - **Evidence:** `doc/05-data/Database-Architecture.md:10-30` depicted non-existent physical FKs (`Stores -> AspNetUsers`, `Stores -> SessionTickets`, and a false self-referencing FK `DataProtectionKeys -> DataProtectionKeys`), while omitting `Orders -> Currencies`, `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments`, and Identity child tables.
   - **Resolution:** Corrected in `doc/05-data/Database-Architecture.md` as part of this audit.

5. **Finding F-05 [Low] — Redundant Alternate Key `AK_OrderItems_StoreId_Id`**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/OrderConfiguration.cs:98-99` defines both `AK_OrderItems_StoreId_OrderId_Id` and `AK_OrderItems_StoreId_Id`; only `AK_OrderItems_StoreId_OrderId_Id` is referenced by FKs (`FulfillmentAttemptItems`, `InventoryAdjustments`).

---

### 11. Recommended Changes, Risks & Prioritized Backlog *(Historical Findings — Superseded by Section I)*

> **Note:** `Historical Findings — Superseded by Section I (Final Consolidated Engineering Decision Matrix).` Section 11 is preserved for historical traceability; **Section I** is the authoritative reference in this report for current statuses and engineering decisions.

| Priority | Change Set | Scope | Risk / Trade-off |
|---|---|---|---|
| **P1** | `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) | 1 config + 1 migration + test | Low risk; `AK_Products_StoreId_Id` already exists; `Restrict` preserves archived-product cart visibility. |
| **P1** | `SqlSessionTicketStore.StoreAsync` `Guid.Empty` hardening + `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) + `IX_SessionTickets_UserId` + `AspNetUsers.StoreId -> Stores.Id` (`Restrict`) + tenant-consistency decision | 1 auth store + 1 config + 1 migration + tests | Medium risk; must harden `Guid.Empty` fallback and decide Option 1 vs Option 2 for `StoreId` consistency across `PlatformAdmin` (`NULL`) and store-scoped users. |
| **P2** | `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) + `CheckoutService` transaction statement reorder | 1 config + 1 service change + 1 migration + tests | Medium risk; must preserve `ReadCommitted` transaction atomicity, rollback on `fencedRows == 0`, lease recovery, and reconciliation. |

---

### 12. Corrected ERD

Updated in [`doc/05-data/Database-Architecture.md`](file:///c:/Users/ayhm3/source/RetailFlow/doc/05-data/Database-Architecture.md#L9-L55) with corrected Mermaid ER cardinalities (`Stores ||--o| StoreSettings`, `Products ||--o| InventoryItems`, `FulfillmentAttemptItems |o--o{ InventoryAdjustments`, `Stores |o..o{ AspNetUsers`, `Stores |o..o{ SessionTickets`, `Orders |o..o{ CheckoutRequests`), explicit inclusion of Customer & Historical references (`Carts.CustomerId`, `CheckoutRequests.CustomerId`, `Orders.CustomerId`, `Orders.DeliveryZoneId`), and clear labeling as **Selected Logical & Historical References** alongside **Physical Foreign Keys (28)** and **Standalone Infrastructure (`DataProtectionKeys`)**.

---

### 13. Verification Evidence

- EF Core runtime metadata extracted via `RetailFlowDbContext.Model.GetEntityTypes()` / `GetForeignKeys()` (`26` entity types, `28` FKs, `8` AKs).
- SQL Server system catalog (`sys.foreign_keys`, `sys.foreign_key_columns`, `sys.key_constraints`, `sys.indexes`, `sys.columns`) queried directly on `RetailFlowProduct` (`28` FKs, `0` disabled, `0` untrusted).
- Read-only `NOT EXISTS` orphan and cross-tenant mismatch queries executed across all `14` candidate/logical relationships (`0` orphans, `0` mismatches).


---

## Phase 7.0.2 / 7.0.3 — Final Referential Integrity Engineering Review & Corrections

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Source Classification Key:** `[Official Documentation]` | `[Framework Source Code]` | `[Security Guidance]` | `[Expert Engineering Opinion]` | `[Project-Specific Architectural Decision]`

#### Mandatory References & Classifications
- **SQL Server — Primary and Foreign Key Constraints** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Create Foreign Key Relationships** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Referential Constraints (`MATCH_OPTION = SIMPLE`)** (`https://learn.microsoft.com/en-us/sql/relational-databases/system-information-schema-views/referential-constraints-transact-sql?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Indexes** (`https://learn.microsoft.com/en-us/sql/relational-databases/indexes/indexes?view=sql-server-ver17`) — `[Official Documentation]`
- **EF Core 10 — Alternate Keys / Transactions / Saving Data / ExecuteUpdate** (`https://learn.microsoft.com/en-us/ef/core/modeling/keys`, `https://learn.microsoft.com/en-us/ef/core/saving/transactions`, `https://learn.microsoft.com/en-us/ef/core/saving/`) — `[Official Documentation]`
- **EF Core 10 Framework Source — `Property.cs` (Key Properties Non-Nullable Rule)** (`https://github.com/dotnet/efcore/blob/v10.0.0/src/EFCore/Metadata/Internal/Property.cs`) — `[Framework Source Code]` (EF Core throws if a property included in a Primary Key or Alternate Key is nullable/optional).
- **OWASP — Multi-Tenant Security Cheat Sheet** (`https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html`) — `[Security Guidance]` (composite keys are one defense-in-depth option alongside tenant context trust and negative integration tests, not a universal requirement).
- **Milan Jovanović — Multi-Tenant Applications With EF Core** (`https://milanjovanovic.tech/blog/multi-tenant-applications-with-ef-core`, published May 19, 2023) — `[Expert Engineering Opinion]` (EF Core query filter & tenant resolution patterns; predates .NET 10 / EF Core 10).

---

### Section A — Supporting Index Strategy (Corrected)

#### A.1 Classification & `SHOWPLAN_TEXT` Qualification
- **Referential Integrity vs Index Requirement:** SQL Server does **not** require an index on dependent FK columns to enforce referential integrity (`[Official Documentation]`). An index on FK columns is a **query/DML performance optimization** (or operational risk mitigation against table scans on parent deletes/updates or frequent lookups), not a relational correctness requirement.
- **Estimated Plan Limitation (`SET SHOWPLAN_TEXT ON`):** All SQL Server plans below were captured using `SET SHOWPLAN_TEXT ON` on an empty development database (`RetailFlowProduct`, 0 transactional rows). `SHOWPLAN_TEXT` produces an **Estimated Execution Plan** without executing the query and therefore **cannot** prove Actual Logical Reads, Actual Rows, Actual CPU Time, Actual Duration, or production workload benefit.

#### A.2 Candidate Index Evaluations
1. **`IX_SessionTickets_UserId` (`SessionTickets.UserId -> AspNetUsers.Id`):**
   - *FK Enforcement Need:* Not required by SQL Server to create/enforce the FK.
   - *Query Path:* `AuthService.DeactivateUserAsync` (`365-367`), `ResetPasswordAsync` (`435-437`), MFA revocation (`760, 817`), `SqlSessionTicketStore.RenewAsync` (`127-129`).
   - *Current Indexes / Leading Keys:* `PK_SessionTickets` (`Key`), `IX_SessionTickets_ExpiresAtUtc` (`ExpiresAtUtc`), `IX_SessionTickets_AbsoluteExpiresAtUtc` (`AbsoluteExpiresAtUtc`). None lead with `UserId`.
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_SessionTickets, WHERE:(UserId=@1))`.
   - *Missing Runtime Evidence:* Actual logical reads / CPU / table size under production session concurrency.
   - *Write & Storage Cost:* Low (narrow `uniqueidentifier` non-clustered index on ephemeral session table).
   - *Final Decision:* **`Recommended`** (high operational priority for session revocation performance, **not** `Required` for FK integrity).
2. **`IX_CartItems_StoreId_ProductId` (`CartItems(StoreId, ProductId) -> Products(StoreId, Id)`):**
   - *FK Enforcement Need:* Not required by SQL Server to create/enforce the FK.
   - *Query Path:* Product-scoped cart lookups/checks (`CartService.GetCartAsync`, future Product delete/update FK checks).
   - *Current Index / Leading Keys:* `UX_CartItems_StoreId_CartId_ProductId` (`StoreId, CartId, ProductId`) (`CartConfiguration.cs:54-56`). Because `CartId` sits between `StoreId` and `ProductId`, SQL Server cannot seek on `(StoreId, ProductId)` (`[Official Documentation]`).
   - *Estimated Plan Observation:* `Index Seek(UX_CartItems_StoreId_CartId_ProductId, SEEK:(StoreId=@1), WHERE:(ProductId=@2))` — seeks on `StoreId` only, then scans all cart items in that store.
   - *Missing Runtime Evidence:* Actual per-store `CartItems` cardinality and read/write ratio.
   - *Write & Storage Cost:* Low-Medium (narrow 2-GUID index maintained on cart item mutations).
   - *Final Decision:* **`Recommended`** (conditional on workload / FK enforcement if `FK_CartItems_Products_StoreId_ProductId` is added).
3. **`IX_CheckoutRequests_StoreId_OrderId` (`CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)`):**
   - *FK Enforcement Need:* Not required by SQL Server.
   - *Query Path:* `MaintenanceBackgroundService` (`121-140`) queries by `(ExpiresAtUtc, Status, LeaseExpiresAtUtc)`, and `CheckoutService` queries by `(StoreId, CustomerId, IdempotencyKey)` or `Id`; no active runtime query filters by `(StoreId, OrderId)`.
   - *Current Index / Leading Keys:* `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey` (`StoreId, CustomerId, IdempotencyKey`).
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_CheckoutRequests, WHERE:(StoreId=@1 AND OrderId=@2))`.
   - *Filtered vs Unfiltered (`WHERE OrderId IS NOT NULL`):* `Unverified Workload Assumption` — `RetailFlowProduct` currently has `0` `CheckoutRequests` rows, so no Completed-vs-InProgress distribution can be asserted. Regardless, filtering requires `QUOTED_IDENTIFIER ON` and limits parameterized query reuse, while `MaintenanceBackgroundService` queries by `ExpiresAtUtc`. Filtered index is **Not Needed**.
   - *Missing Runtime Evidence:* Actual query workload needing `(StoreId, OrderId)` lookup.
   - *Write & Storage Cost:* Low, but unnecessary without a query path.
   - *Final Decision:* **`Optional`**.
4. **`IX_AspNetUsers_StoreId` (`AspNetUsers.StoreId -> Stores.Id`):**
   - *FK Enforcement Need:* Not required by SQL Server.
   - *Query Path:* `ScopedUserStore` queries filter by `(StoreId, Id/NormalizedEmail/NormalizedUserName)`.
   - *Current Index / Leading Keys:* `UX_AspNetUsers_StoreId_NormalizedEmail` (`StoreId, NormalizedEmail`, filtered `WHERE [StoreId] IS NOT NULL`).
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_AspNetUsers, WHERE:(StoreId=@1))` because SQL Server cannot match a filtered index (`StoreId IS NOT NULL`) to a general parameterized `@1` predicate without `IS NOT NULL`.
   - *Missing Runtime Evidence:* Actual `Stores` delete/update frequency (currently `Stores` are never hard-deleted) and store-wide user listing metrics.
   - *Write & Storage Cost:* Very low.
   - *Final Decision:* **`Optional`** (do not duplicate without workload evidence).

#### A.3 Index Decision Matrix

| Candidate FK | Current Supporting Index | Proposed Index | Estimated Plan (`SHOWPLAN_TEXT`) | Missing Runtime Evidence | Write Cost | Decision |
|---|---|---|---|---|---|---|
| `SessionTickets.UserId -> AspNetUsers.Id` | None | `IX_SessionTickets_UserId` | `Clustered Index Scan(PK_SessionTickets)` | Actual reads / session volume | Low | **Recommended** |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` | `UX_CartItems_StoreId_CartId_ProductId` | `IX_CartItems_StoreId_ProductId` | `Index Seek` on `StoreId` + residual `WHERE` on `ProductId` | Actual per-store cart item counts | Low-Medium | **Recommended** |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` | None | `IX_CheckoutRequests_StoreId_OrderId` | `Clustered Index Scan(PK_CheckoutRequests)` | Actual `(StoreId, OrderId)` query workload | Low | **Optional** |
| `AspNetUsers.StoreId -> Stores.Id` | `UX_AspNetUsers_StoreId_NormalizedEmail` (filtered) | `IX_AspNetUsers_StoreId` | `Clustered Index Scan(PK_AspNetUsers)` | Actual store-wide query/delete workload | Very Low | **Optional** |

---

### Section B — Identity / Session Tenant Consistency (Corrected)

#### B.1 `NameIdentifier` Validation (`SqlSessionTicketStore.StoreAsync:60-61`)
Current code:
```csharp
var userIdClaim = ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
var userId = Guid.TryParse(userIdClaim, out var parsedUserId) ? parsedUserId : Guid.Empty;
```
- **Defect:** Missing claim, malformed string, and `Guid.Empty` (`00000000-0000-0000-0000-000000000000`, which passes `Guid.TryParse`) all produce `Guid.Empty` (`RenewAsync:125` even guards `existing.UserId != Guid.Empty`).
- **SignIn Flows:** Normal ASP.NET Core Identity sign-ins (`RetailFlowClaimsPrincipalFactory`) emit `user.Id` (`Guid` != `Guid.Empty`). No anonymous/system `SessionTickets` exist in Product Host.
- **Required Validation Rules (per failure mode):**
  - *Missing / Malformed / `Guid.Empty` `NameIdentifier` in `StoreAsync`:* Reject before SQL persistence (`InvalidOperationException`), never coerce to `Guid.Empty`.
  - *User no longer exists or `IsActive == false` during request validation:* `RetailFlowCookieEvents.ValidatePrincipal` (`lines 113-119`) already rejects principal (`context.RejectPrincipal()`) and signs out (`SignOutAsync`).

#### B.2 `store_id` Claim Validation (`SqlSessionTicketStore.StoreAsync:62-63`)
Current code:
```csharp
var storeIdClaim = ticket.Principal.FindFirstValue("store_id");
Guid? storeId = Guid.TryParse(storeIdClaim, out var parsedStoreId) ? parsedStoreId : null;
```
- **Defect:** Missing `"store_id"`, malformed `"store_id"`, and `Guid.Empty` are silently treated identically as `null`.
- **RetailFlow Accepted Roles (`AppRole`):** `PlatformAdmin`, `MerchantOwner`, `Customer`.
- **Required Validation Matrix:**

| Principal Role | `store_id` Claim | Expected Result |
|---|---|---|
| `PlatformAdmin` | Missing | **Accept** (`StoreId = null`) |
| `PlatformAdmin` | Valid `StoreId` | **Reject** |
| `PlatformAdmin` | Malformed / `Guid.Empty` | **Reject** |
| `Customer` of Store A | Store A | **Accept** |
| `MerchantOwner` of Store A | Store A | **Accept** |
| Tenant User (`Customer` / `MerchantOwner`) | Missing | **Reject** |
| Tenant User (`Customer` / `MerchantOwner`) | Malformed | **Reject** |
| Tenant User (`Customer` / `MerchantOwner`) | `Guid.Empty` | **Reject** |
| Tenant User of Store A | Store B | **Reject** |
| Unknown / Unsupported Role | Any | **Reject** (fail closed) |

#### B.3 Authoritative User / Store Match & `ScopedUserStore` Boundary
- **Boundary Limitation:** Two separate FKs (`SessionTickets.UserId -> AspNetUsers.Id` and `SessionTickets.StoreId -> Stores.Id`) verify that each ID exists independently, **not** that `SessionTickets.StoreId == AspNetUsers.StoreId`.
- **7 Mandatory Invariants for `SessionTicket` Creation:** (1) `UserId` is valid non-empty `Guid`; (2) user exists in `AspNetUsers` (authoritative DB); (3) user `IsActive == true` (authoritative DB); (4) principal role matches user's actual `AspNetUserRoles` (authoritative DB); (5) user's `AspNetUsers.StoreId` matches session `StoreId` (authoritative DB); (6) `PlatformAdmin` has `StoreId == null`; (7) tenant user (`Customer`/`MerchantOwner`) has non-null valid `StoreId` in `Stores`.
- **`ScopedUserStore` / `IdentityLookupScope` Consideration:** `SqlSessionTicketStore` runs inside an isolated `IServiceScopeFactory.CreateAsyncScope()`, where `IIdentityLookupScopeAccessor.Current` may be `null` (`ScopedUserStore` fails closed when scope is missing). Verifying `AspNetUsers.StoreId` and `IsActive` inside `StoreAsync` must either run within an established `IdentityLookupScope` (matching the request's scope) or perform an explicit read-only projection query on `RetailFlowDbContext.Users` that compares `(u.Id == userId && u.IsActive && u.StoreId == expectedStoreId)` without relaxing `ScopedUserStore`'s fail-closed rules for general Identity operations.

#### B.4 Option 1 (Current Recommendation) vs Option 2 (Not Approved)
- **Option 1 (`Approved Design Direction` — Pending Owner Sign-Off):**
  - `SessionTickets.UserId -> AspNetUsers.Id` (`DeleteBehavior.Cascade`) + `IX_SessionTickets_UserId` (`Recommended`).
  - `SessionTickets.StoreId -> Stores.Id` (`DeleteBehavior.NoAction`).
  - `AspNetUsers.StoreId -> Stores.Id` (`DeleteBehavior.Restrict` / SQL `NO_ACTION`).
  - **Scope of Guarantee:** SQL Server enforces that `UserId` exists and non-null `StoreId` exists; **SQL Server does NOT enforce `SessionTickets.StoreId == AspNetUsers.StoreId`**. That match is enforced by the strict application-level invariant in `StoreAsync` + `RetailFlowCookieEvents`, verified by **negative SQL Server integration tests** (not just unit tests).
- **Option 2 (`Not Approved — Current EF Core Model Compatibility Issue`):**
  - Proposing `AspNetUsers(StoreId, Id)` as a composite Alternate Key fails in **EF Core 10** because EF Core requires all key properties (Primary Key and Alternate Key) to be non-nullable (`[Framework Source Code]`: `Property.cs`), and `AspNetUsers.StoreId` is `Guid?` (`null` for `PlatformAdmin`). Furthermore, Alternate Keys are not interchangeable with filtered unique indexes, and SQL Server `MATCH_OPTION = SIMPLE` would still skip checking `(StoreId, UserId)` whenever `StoreId IS NULL`.
  - Converting `StoreId` to non-nullable or introducing a `ScopeId`/`TenantScopeId` discriminator is a **separate architectural decision requiring an ADR** (`Deferred Architecture Decision`).

#### B.5 Delete Lifecycle Clarification
- `AuthService.DeactivateUserAsync` (`lines 349-370`) performs **Soft Deactivation** (`IsActive = false`, `UpdateSecurityStampAsync`, explicit `SessionTickets.ExecuteDeleteAsync`).
- `DeleteBehavior.Cascade` on `SessionTickets.UserId -> AspNetUsers.Id` applies **only to Hard Delete** (e.g., future admin/GDPR purge or `UserStore.DeleteAsync`), and does **not** replace explicit session revocation during Soft Deactivation, password reset, or MFA changes.

---

### Section C — Checkout Transaction Safety (Corrected)

#### C.1 Current vs Proposed Statement Sequence (`CheckoutService.cs`)
- **Current Behavior (`lines 208-271`):** Stages `Order`, `OrderItems`, `InventoryItem.Reserve`, `CartItems.RemoveRange` in Change Tracker → `BeginTransactionAsync(ReadCommitted)` → `ExecuteUpdateAsync` sets `CheckoutRequests.OrderId = order.Id` (`lines 235-248`) → `fencedRows == 0` check → `SaveChangesAsync()` (`line 267`) → `CommitAsync()` (`line 269`).
- **Proposed Behavior (Future P2 — Not Yet Implemented):**
  1. `BeginTransactionAsync(IsolationLevel.ReadCommitted)`.
  2. `SaveChangesAsync()` (inserts `Order`, `OrderItems`, updates `InventoryItems`, deletes `CartItems`) — all within the same `DbContext` and explicit `tx`.
  3. `ExecuteUpdateAsync` on `CheckoutRequests` (sets `OrderId = order.Id`, `Status = Completed`, `CompletedAtUtc`, `ExpiresAtUtc`, fenced on `ClaimToken`, `Status == InProgress`, `LeaseExpiresAtUtc > completionNow`).
  4. If `fencedRows == 0`: rollback `tx`, clear Change Tracker, run `ReconcileInNewScopeAsync`.
  5. If `fencedRows == 1`: set `commitAttempted = true` immediately before `tx.CommitAsync()`.
  6. `tx.CommitAsync()`.

#### C.2 Rollback Cancellation & Connection Failure Analysis
- **Current Gap (`line 252`):** `await tx.RollbackAsync(cancellationToken);` passes the HTTP request's `cancellationToken`.
  - *Cancellation before `RollbackAsync`:* `RollbackAsync(cancellationToken)` throws `OperationCanceledException` immediately without sending `ROLLBACK TRANSACTION`; cleanup relies on `await using var tx` (`DisposeAsync`), which attempts to roll back an uncommitted `SqlTransaction` synchronously/asynchronously unless the underlying `SqlConnection` is already closed/broken.
  - *Cancellation during `RollbackAsync`:* Can interrupt the client wait; SQL Server rolls back uncommitted transactions when the connection closes/resets, **provided** the connection is not pooled in a dirty state (ADO.NET resets connection state on return, or closes broken connections).
  - *Recommendation for Future P2:* Use a bounded non-request token (e.g., `CancellationToken.None` or a short `CancellationTokenSource` timeout such as 5s) on `tx.RollbackAsync(...)` so client disconnect does not abort explicit rollback, while still handling `SqlException`/broken connection via `try/finally` disposal and `ReconcileInNewScopeAsync`.
- **Commit Uncertainty (`commitAttempted`):** Setting `commitAttempted = true` immediately before `tx.CommitAsync()` preserves `ReconcileInNewScopeAsync` (`lines 296-307, 677-717`) so a dropped ACK after `CommitAsync` reconciles accurately.

#### C.3 Deterministic Lost-Lease & Required SQL Server Integration Tests
All 6 scenarios must run against real **SQL Server** (no EF InMemory, no `Thread.Sleep`), using a **fresh `DbContext`** to assert final database state:
1. `Checkout_Success_InsertsOrderBeforeCompletingRequest`
2. `Checkout_LostLease_RollsBackOrderAndInventoryAndCartChanges` — uses `ICheckoutFinalizationHook` (`CheckoutService.cs:18-21, 226-229`) with an independent `DbContext` to expire/reclaim the `CheckoutRequest` `ClaimToken` before `tx`, then asserts in a fresh `DbContext` that `fencedRows == 0` rolled back `Orders`, `OrderItems`, `InventoryItems.Reserved`, and `CartItems`, while preserving the reclaimed/winning `CheckoutRequest` state.
3. `Checkout_InvalidStoreOrderReference_IsRejectedByCompositeForeignKey`
4. `Checkout_SaveChangesFailure_RollsBackAllWrites`
5. `Checkout_ConcurrentClaim_ReplayBehaviorRemainsUnchanged`
6. `Checkout_RequestCancelledBeforeRollback_StillRollsBackAndPreservesConsistency`

---

### Section D — Updated Prioritized Backlog

| Item | Category | Summary | Prerequisites |
|---|---|---|---|
| **B-01** | `Recommended — Pending Owner Approval` | Option 1 for Identity/Session FKs (`SessionTickets.UserId -> AspNetUsers.Id` `Cascade`, `SessionTickets.StoreId -> Stores.Id` `NoAction`, `AspNetUsers.StoreId -> Stores.Id` `Restrict`) + `IX_SessionTickets_UserId` (`Recommended`) | `Implementation Prerequisite`: harden `SqlSessionTicketStore.StoreAsync` (`NameIdentifier` + `Guid.Empty` + `store_id` + `SecurityStamp` + `RoleClaimType` vs DB role membership) + negative integration tests. |
| **B-02** | `Recommended — Pending Owner Approval` | `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) + `IX_CartItems_StoreId_ProductId` (`Recommended`) | Negative cross-tenant `CartItem` integration test. |
| **B-03** | `Implementation Prerequisite` / `Pending Owner Approval` | `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) + `CheckoutService` statement reorder + bounded rollback token | Pass all 6 SQL Server checkout/rollback/cancellation integration tests. |
| **B-04** | `Pending Engineering Evidence` | Populated-data anti-join integrity check & actual workload query-plan verification for `IX_CheckoutRequests_StoreId_OrderId` / `IX_AspNetUsers_StoreId` | Staging/populated dataset + runtime Query Store / actual execution plans. |
| **B-05** | `Deferred Architecture Decision` | Option 2 / `ScopeId` (`TenantScopeId`) DB-level enforcement of `SessionTickets.StoreId == AspNetUsers.StoreId` across `PlatformAdmin` and store users | Formal ADR evaluating `AspNetUsers` domain/schema impact. |
| **B-06** | `Optional Optimization` | Remove redundant `AK_OrderItems_StoreId_Id` (`OrderConfiguration.cs:99`) | Confirm no external consumers reference the constraint name. |


---

## Phase 7.0.4 — ITicketStore Scope Boundary & Identity Validation Review

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Audit Status:** `Partially Verified` *(analysis complete from source code; implementation & SQL Server integration tests not yet executed)*

---

### 1. DI Scope Boundary & Singleton/Scoped Lifetime Analysis

Verified directly from source:
1. `ITicketStore` (`SqlSessionTicketStore`) is registered as **Singleton** (`src/RetailFlow.Api/Hosting/ProductHostExtensions.cs:48, 69`) and attached to Cookie Authentication `options.SessionStore`.
2. `IIdentityLookupScopeAccessor` (`IdentityLookupScopeAccessor`) is registered as **Scoped** (`src/RetailFlow.Infrastructure/DependencyInjection.cs:59`).
3. `SqlSessionTicketStore.StoreAsync` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:67`) creates a new **Child DI Scope** via `_scopeFactory.CreateAsyncScope()`.
4. **Child Scope Isolation:** Because `IIdentityLookupScopeAccessor` is `Scoped`, the instance resolved inside `StoreAsync`'s Child DI Scope is a fresh object with `Current == null` — it **does NOT inherit** `Current` from the active HTTP Request Scope (`src/RetailFlow.Infrastructure/Identity/IdentityLookupScope.cs:48-61`).
5. **Impact on `UserManager` / `ScopedUserStore`:** `ScopedUserStore.RequireCurrentScope()` (`src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs:310-315`) throws `InvalidOperationException("Identity lookup scope is not established. Unscoped Identity UserStore access is forbidden.")` if `UserManager` is invoked inside the Child Scope without first calling `SetCurrent(...)` on that Child Scope's `IIdentityLookupScopeAccessor`. Scoped services must **never** be injected directly into Singleton `SqlSessionTicketStore`.

---

### 2. Comparison: Direction 1 vs Direction 2

#### Direction 1 — Server-Generated Principal Trust
- **Evidence:** All current Product Host sign-ins flow through `AuthService.RegisterCustomerAsync` (`AuthService.cs:120`) and `AuthService.SignInSessionAsync` (`AuthService.cs:1018-1020`), using `SignInManager` + `RetailFlowClaimsPrincipalFactory` (`lines 22-52`) after `ScopedUserStore` has already validated the user.
- **Limitation:** Trusts `AuthenticationTicket.Principal` claims without re-checking `AspNetUsers` at ticket-persistence time. If any future endpoint, handler, or test calls `HttpContext.SignInAsync(...)` with a stale, deactivated, or cross-tenant principal, `StoreAsync` would persist a valid `SessionTicket`.

#### Direction 2 — Scoped User Revalidation (Inside Child DI Scope)
1. Parse and strictly validate `NameIdentifier`, `"store_id"`, and `ClaimTypes.Role` (Section 3 below).
2. Create Child DI Scope (`_scopeFactory.CreateAsyncScope()`).
3. Resolve the Child Scope's `IIdentityLookupScopeAccessor` and call `SetCurrent(IdentityLookupScope.ForPlatform())` for `PlatformAdmin`, or `SetCurrent(IdentityLookupScope.ForStore(storeId))` for `Customer`/`MerchantOwner`.
4. Resolve `UserManager<RetailFlowIdentityUser>` (backed by `ScopedUserStore` — **zero unscoped `UserStore` access**).
5. Load `user = await userManager.FindByIdAsync(userId)` (enforces existence and tenant `StoreId` match via `ScopedUserStore.EnsureUserMatchesCurrentScope`), verify `user.IsActive == true`, verify `user.StoreId == expectedStoreId`, and verify `await userManager.GetRolesAsync(user)` matches the principal's single role.
6. Reject with `InvalidOperationException` before `SessionTickets.Add(...)` / `SaveChangesAsync()` on any mismatch.

| Dimension | Direction 1 (Principal Trust) | Direction 2 (Scoped User Revalidation) |
|---|---|---|
| **Security (Defense in Depth)** | Relies on callers only using `AuthService` + `RetailFlowCookieEvents` on later requests | **Enforces all 7 invariants at ticket creation** via `ScopedUserStore` even for non-standard `SignInAsync` callers |
| **Complexity** | Low (claims-only validation) | Low-Medium (3 lines to set Child Scope + `UserManager` check) |
| **Performance** | Zero extra DB queries on sign-in | 1 PK user + role lookup **on sign-in only** (not per HTTP request) |
| **Consistency** | Claims could diverge from DB between `SignInAsync` and `StoreAsync` | User, Store, Role, and SecurityStamp consistency is verified at the time of revalidation, but is not atomically guaranteed through SessionTicket persistence under the current design |
| **Testability** | Easy to unit-test; weak against forged-principal regression | Directly testable in SQL Server integration tests (including Child Scope isolation) |

- **Recommended Decision:** **Direction 2 — Scoped User Revalidation** (pending owner sign-off) paired with `Option 1` FKs (`SessionTickets.UserId -> AspNetUsers.Id` `Cascade`, `SessionTickets.StoreId -> Stores.Id` `NoAction`, `AspNetUsers.StoreId -> Stores.Id` `Restrict`). It preserves `ScopedUserStore`'s zero-unscoped-access guarantee while closing the Child Scope gap cleanly.

---

### 3. Strict Claims & Role Validation Policy

#### Claims Validation Policy (`SqlSessionTicketStore.StoreAsync`)
- **`ClaimTypes.NameIdentifier`:** Must appear **exactly once**, parse as `Guid`, and be `!= Guid.Empty`. Missing, duplicate, malformed, or `Guid.Empty` values must throw `InvalidOperationException` before SQL persistence.
- **`"store_id"`:** Must appear **at most once** (reject duplicate `"store_id"` claims).
  - For `PlatformAdmin`: `"store_id"` must be **missing** (`StoreId = null`). Any present `"store_id"` (valid, malformed, or `Guid.Empty`) is rejected.
  - For `Customer` / `MerchantOwner`: `"store_id"` must be **present**, parse as `Guid`, and be `!= Guid.Empty`. Missing, malformed, or `Guid.Empty` values are rejected.

#### Role Validation Policy (`SqlSessionTicketStore.StoreAsync` & `GetLifetimes`)
- **Current Defect (`SqlSessionTicketStore.cs:178-191`):** `GetLifetimes` checks `IsInRole(PlatformAdmin)`, then `IsInRole(MerchantOwner)`, and silently defaults **any other/missing/unknown role** to `(CustomerIdleLifetime, CustomerAbsoluteLifetime)` — and does not reject multiple conflicting roles (e.g., `PlatformAdmin` + `Customer`).
- **Required Policy:** Extract all `principal.FindAll(ClaimTypes.Role)` (or identity role claims), require **exactly 1** distinct role belonging to `{PlatformAdmin, MerchantOwner, Customer}`. Reject missing roles, unknown/unsupported roles, and multiple conflicting roles with `InvalidOperationException` (never fall back to `Customer`).

---

### 4. Required SQL Server Integration Test Matrix

All tests must run against real **SQL Server** (not EF InMemory):

| # | Test Scenario | Expected Outcome |
|---|---|---|
| 1 | Tenant User (`Customer` / `MerchantOwner`) of Store A signs in | `SessionTicket` persisted with `UserId` and `StoreId = Store A` |
| 2 | Tenant User principal missing `"store_id"` reaches `StoreAsync` | Rejected (`InvalidOperationException`); 0 `SessionTickets` written |
| 3 | Tenant User of Store A with `"store_id" = Store B` reaches `StoreAsync` | Rejected by `ScopedUserStore` / revalidation; 0 `SessionTickets` written |
| 4 | `PlatformAdmin` without `"store_id"` signs in | `SessionTicket` persisted with `UserId` and `StoreId = NULL` |
| 5 | `PlatformAdmin` with `"store_id"` reaches `StoreAsync` | Rejected (`InvalidOperationException`); 0 `SessionTickets` written |
| 6 | Principal with unknown role or multiple conflicting roles reaches `StoreAsync` | Rejected (`InvalidOperationException`); `GetLifetimes` does not default to `Customer` |
| 7 | Deactivated user (`IsActive = false`) reaches `StoreAsync` | Rejected; 0 `SessionTickets` written |
| 8 | Child DI Scope starts with `IIdentityLookupScopeAccessor.Current == null`, sets scope before `UserManager` | Succeeds without unscoped `UserStore` access |
| 9 | Customer Registration auto-sign-in (`RegisterCustomerAsync`) | Succeeds end-to-end with valid `SessionTicket` |
| 10 | Standard Login & MFA Sign-in (`VerifyPasswordAndSignInAsync`) | Succeeds end-to-end with valid `SessionTicket` and `amr=mfa` |

---

### 5. Implementation Prerequisites (Before Writing Code or Migrations)
1. Owner approval of **Direction 2 + Option 1** (`IX_SessionTickets_UserId` + FKs).
2. Update `SqlSessionTicketStore.StoreAsync` and `GetLifetimes` per Section 2 & Section 3.
3. Add the 10 SQL Server integration tests above + negative FK constraint tests (`547`) before/alongside the EF Core migration.


---

## Phase 7.0.5 — Security Stamp & Identity Role Consistency Audit

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Audit Status:** `Partially Verified` *(source-code & schema analysis complete; SQL diagnostics ran on empty `RetailFlowProduct` [`0` users]; implementation & tests not yet executed)*

---

### Section E — Security Stamp Consistency

#### E.1 Current Behavior & Lifecycle
- `RetailFlowClaimsPrincipalFactory.GenerateClaimsAsync` (`src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs:22-24`) calls `base.GenerateClaimsAsync(user)` (`UserClaimsPrincipalFactory<TUser, TRole>` in ASP.NET Core Identity 10), which emits the Security Stamp claim using `IdentityOptions.ClaimsIdentity.SecurityStampClaimType` (`AspNet.Identity.SecurityStamp` by default).
- **Lifecycle:**
  1. User authenticates via `AuthService` -> `SignInManager` invokes `RetailFlowClaimsPrincipalFactory.GenerateClaimsAsync(user)`.
  2. `ClaimsPrincipal` includes `NameIdentifier`, `SecurityStampClaimType`, `RoleClaimType`, and `"store_id"` (for store users).
  3. `SignInManager` calls `HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal, props)`.
  4. Cookie Handler invokes Singleton `ITicketStore` (`SqlSessionTicketStore.StoreAsync`) and persists `SessionTicket`.
  5. On eligible scoped HTTP requests, `RetailFlowCookieEvents.ValidatePrincipal` (`src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs:105`) calls `SecurityStampValidator.ValidatePrincipalAsync(context)`.
  6. `SecurityStampValidatorOptions.ValidationInterval` is configured as `TimeSpan.Zero` (`ProductHostExtensions.cs:73`). In ASP.NET Core Identity 10 (`SecurityStampValidator.cs`), the framework checks **`timeElapsed > ValidationInterval`** (strict `>`, not `>=`):
     - When `timeElapsed == ValidationInterval`, the revalidation condition is **not** triggered.
     - When `timeElapsed > ValidationInterval`, the condition is satisfied and validation executes if control flow reaches `SecurityStampValidator`.
     - With `ValidationInterval = TimeSpan.Zero`: `timeElapsed == TimeSpan.Zero` does **not** trigger validation, whereas `timeElapsed > TimeSpan.Zero` triggers validation.
  - **Constrained Scope of `ValidationInterval = TimeSpan.Zero`:** Validation occurs **only when execution actually reaches `SecurityStampValidator.ValidatePrincipalAsync`** (`RetailFlowCookieEvents.cs:105`). Execution returns *before* `SecurityStampValidator` on: (a) public routes without an established `IdentityLookupScope` (`lines 71-83`), (b) Store scope mismatch (`lines 90-94`, deferred to 403 authorization), (c) Platform scope mismatch (`lines 96-99`), and (d) protected endpoints without an established scope (fail-closed `RejectPrincipal()` at `lines 73-78`). It also does **not** prevent a stale `ClaimsPrincipal` from creating a `SessionTicket` inside `StoreAsync`.

#### E.2 Proposed `StoreAsync` Security Stamp Validation
Inside `StoreAsync`'s Child DI Scope (using `IOptions<IdentityOptions>.Value.ClaimsIdentity.SecurityStampClaimType`, never a hardcoded claim name):
1. `SecurityStampClaimType` claim must appear **exactly once** and be non-empty/non-whitespace.
2. Reloaded `user` via `UserManager.FindByIdAsync` (`ScopedUserStore`) must exist and have `user.IsActive == true`.
3. `user.SecurityStamp` must be non-empty.
4. Principal Security Stamp must equal `user.SecurityStamp` (using `StringComparison.Ordinal` / `FixedTimeEquals` comparison, matching `SecurityStampValidator`'s exact equality check via `UserManager.GetSecurityStampAsync`).
5. Reject (`InvalidOperationException`) before `SessionTickets.Add(...)` / `SaveChangesAsync()` on any failure.

#### E.3 Race Condition Assessment (TOCTOU Window)
> **Architectural Guarantee Statement:** *User, Store, Role, and SecurityStamp consistency is verified at the time of revalidation, but is not atomically guaranteed through SessionTicket persistence under the current design.*

| Scenario | Expected Analysis |
|---|---|
| `SecurityStamp` changed before `StoreAsync` revalidation | Direction 2 reloads `user` and **rejects** the stale principal |
| `SecurityStamp` changed between `StoreAsync` revalidation and `SaveChangesAsync` | **TOCTOU race remains**; `SessionTicket` with old stamp can be persisted |
| Stale `SessionTicket` arrives on an eligible protected request | `SecurityStampValidator` rejects it (`ValidationInterval = TimeSpan.Zero`) |
| Stale `SessionTicket` arrives on a public route without `IdentityLookupScope` | `SecurityStampValidator` is **not** invoked (`RetailFlowCookieEvents.cs:71-83`) |
| Connection / DB failure during persistence | No valid `SessionTicket` is committed |

**Locking & Concurrency Options Evaluated:**
1. **Option A — Accept TOCTOU window + `ValidationInterval = TimeSpan.Zero` on next eligible request (Recommended):** Zero extra lock contention/deadlock risk on `AspNetUsers`; relies on `RetailFlowCookieEvents` to reject on first scoped request.
2. **Option B — `IsolationLevel.Serializable` or `UPDLOCK` on `AspNetUsers` during `StoreAsync`:** Closes the TOCTOU window in SQL Server, but introduces lock contention and deadlock risk with concurrent `UpdateSecurityStampAsync` / session-revocation writes. Not recommended without demonstrated exploit/workload need.
3. **Option C — Optimistic `RowVersion` / stamp-fenced SQL insert:** Requires a custom SQL conditional insert or `AspNetUsers` concurrency token check; adds complexity.

**Current Decision:** Direction 2 remains **Recommended**, with atomic `SecurityStamp`/session persistence explicitly **not guaranteed**.

#### E.4 Required Security Stamp Scenarios
- Valid current Security Stamp → **Accept**
- Missing / Duplicate / Empty Security Stamp Claim → **Reject**
- Stale Security Stamp → **Reject**
- Missing / Inactive database user → **Reject**
- Security Stamp changes between `FindByIdAsync` and `SaveChangesAsync` → Explicitly documented TOCTOU window; mitigated by `ValidationInterval = TimeSpan.Zero` on first request unless pessimistic locking is chosen.

---

### Section F — Identity Role Consistency

#### F.1 Current Role Resolution Defects
1. `AuthService.ResolveSingleStoreRole` (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:1221-1239`) checks `Contains(PlatformAdmin)` -> `null`, then `Contains(MerchantOwner)` -> `MerchantOwner`, then `Contains(Customer)` -> `Customer`. **Defect:** It does not reject a user who holds **both** `MerchantOwner` and `Customer` (silently picks `MerchantOwner`) or `PlatformAdmin` + `Customer` (returns `null`, failing login only incidentally), nor does it reject an extra unknown role alongside a valid one.
2. `SqlSessionTicketStore.GetLifetimes` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:178-191`) silently defaults **any** missing or unknown role to `(CustomerIdleLifetime, CustomerAbsoluteLifetime)` and does not reject multiple conflicting roles.
3. `ScopedUserStore.EnsureRoleAllowedInScope` (`ScopedUserStore.cs:337-365`) prevents `PlatformAdmin` in Store scope and non-`PlatformAdmin` in Platform scope, but does **not** enforce "exactly 1 role per user".

#### F.2 `RoleClaimType` vs Database Role Membership (`AspNetUserRoles`)
- **Actual Product Host Configuration (`DependencyInjection.cs:64-85`):** `AddIdentityCore<RetailFlowIdentityUser>(...)` does **not** override `ClaimsIdentity.RoleClaimType`, `UserIdClaimType`, or `SecurityStampClaimType`. Thus ASP.NET Core Identity 10 defaults apply (`RoleClaimType = ClaimTypes.Role` = `http://schemas.microsoft.com/ws/2008/06/identity/claims/role`). No `AspNetRoleClaims` or `AspNetUserClaims` using `RoleClaimType` exist in `RetailFlowProduct` (`0` rows).
- **ASP.NET Core Identity 10 Behavior (`UserClaimsPrincipalFactory.cs` — `[Framework Source Code]`):** `GenerateClaimsAsync` adds claims from (1) `UserManager.GetRolesAsync` (`AspNetUserRoles`), (2) `RoleManager.GetClaimsAsync` (`AspNetRoleClaims`), and (3) `UserManager.GetClaimsAsync` (`AspNetUserClaims`). Therefore, `Principal.FindAll(RoleClaimType).Count() == 1` does **not** prove `AspNetUserRoles` has 1 row if `AspNetRoleClaims` or `AspNetUserClaims` ever use `RoleClaimType`.
- **Options Evaluated for Principal Role Claims:**
  - *Option 1 — Reserve `RoleClaimType` exclusively for role memberships* (forbid `RoleClaimType` in `AspNetUserClaims`/`AspNetRoleClaims`).
  - *Option 2 — Separate permission/privilege claim type* (use a dedicated claim type such as `"permission"`, never `RoleClaimType`).
  - *Option 3 — Explicit membership validation* (`UserManager.GetRolesAsync` for DB membership + distinct-role check on `RoleClaimType`; cannot distinguish a membership claim from an extra `RoleClaimType` claim with the same type & value).
- **Confirmed Database Rule & Selected Direction:**
  - **Database:** **Exactly One Supported Database Role Membership** in `AspNetUserRoles` (`{PlatformAdmin, MerchantOwner, Customer}`). Reject 0 memberships, >1 memberships, unknown role memberships, and role/store scope mismatches.
  - **Principal:** Reserve `RoleClaimType` exclusively for role memberships (Options 1 + 2), require **exactly 1** `RoleClaimType` claim matching the single DB role from `UserManager.GetRolesAsync(user)`, and fail-closed `GetLifetimes` (never default unknown/missing roles to `Customer`).
  - **Compatibility with `PlatformAdminEnrollment`:** Preserved (`AuthService.cs:983-994`; do not require `amr=mfa` in `StoreAsync`).

---

### Section G — Existing Identity Data Diagnostics (`RetailFlowProduct`)

Executed read-only `SELECT` aggregated diagnostics against `RetailFlowProduct` on `Ayhm` (`MSSQL17.MSSQLSERVER`) — zero PII, emails, password hashes, security stamps, or ticket values accessed or printed:

| Diagnostic Metric | Observed Count | Classification |
|---|---|---|
| `TotalUsers`, `PlatformAdminCount`, `CustomerCount`, `MerchantOwnerCount` | `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `UsersWithZeroRoles`, `UsersWithMultipleRoles`, `UsersWithUnsupportedRole` | `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `PlatformAdminWithStoreId`, `CustomerWithNullStoreId`, `MerchantOwnerWithNullStoreId`, `StoreUsersWithMultipleRoles` | `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `InactiveUsersWithSessionTickets`, `SessionStoreMismatchCount`, `OrphanSessionTickets`, `GuidEmptySessionTickets`, `TenantSessionTicketsWithNullStoreId` | `0`, `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |

- **Limitation:** Because `RetailFlowProduct` was freshly recreated in Phase 6.2, it has `0` users and `0` session tickets. Zero violations here do **not** verify historical/production data integrity.

---

### Section H — Session Creation Lifecycle & Integration Test Plan

#### H.1 Reviewed Sign-In Flows (`AuthService.cs` & `ProductHostExtensions.cs`)
- **Middleware Order (`ProductHostExtensions.cs:224-229`):** `UseRouting()` → `UseRateLimiter()` → `UseMiddleware<RetailFlowIdentityScopeMiddleware>()` → `UseAuthentication()`. Request Scope remains independent of `ITicketStore`'s Child DI Scope.

| Sign-in Flow | Source Location | Principal Factory | Role Claims | `store_id` Claim | Security Stamp | `StoreAsync` Expected |
|---|---|---|---|---|---|---|
| Customer Registration auto-sign-in | `AuthService.cs:104-121` | `RetailFlowClaimsPrincipalFactory` (committed `tx` before `SignInAsync`) | `Customer` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| Store User / Customer Login | `AuthService.cs:218-224, 998, 1020` | `RetailFlowClaimsPrincipalFactory` | `Customer` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| MerchantOwner Login | `AuthService.cs:218-224, 998, 1020` | `RetailFlowClaimsPrincipalFactory` | `MerchantOwner` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| PlatformAdmin Login (MFA verified) | `AuthService.cs:253, 998, 1019` | `RetailFlowClaimsPrincipalFactory` + `amr=mfa` | `PlatformAdmin` (1) | Missing (`null`) | Current `user.SecurityStamp` | **Accept** |
| `PlatformAdminEnrollment` (pre-MFA) | `AuthService.cs:983-994, 1020` | `RetailFlowClaimsPrincipalFactory` (no `amr=mfa`) | `PlatformAdmin` (1) | Missing (`null`) | Current `user.SecurityStamp` | **Accept** |
| `EnableTwoFactorAsync` | `AuthService.cs:564-647` | `RetailFlowClaimsPrincipalFactory` + `amr=mfa` | User's single role | Store `Guid` or missing (`PlatformAdmin`) | Rotated inside `tx` before `SignInSessionAsync` | **Accept** (re-issues MFA session, `revokeOtherSessions: true`) |
| `ConfirmTwoFactorReplacementAsync` | `AuthService.cs:686-771` | None (`SignOutAsync` at `line 766`) | — | — | Rotated + tickets deleted (`758-760`) | N/A (signs out; no new ticket) |
| `DisableTwoFactorAsync` | `AuthService.cs:773-828` | None (`SignOutAsync` at `line 823`) | — | — | Rotated + tickets deleted (`815-817`) | N/A (signs out; no new ticket) |
| `RegenerateRecoveryCodesAsync` | `AuthService.cs:830-870` | `RetailFlowClaimsPrincipalFactory` (`mfaVerifiedInSession: currentHadMfa`) | User's single role | Store `Guid` or missing (`PlatformAdmin`) | Rotated (`856`) before `SignInSessionAsync` (`865`) | **Accept** (re-issues session preserving `amr=mfa`, `revokeOtherSessions: true`) |

#### H.1b Corrected MFA Session Lifecycle Matrix
| Operation | Security Stamp | Existing Tickets | New SignIn | `amr=mfa` |
|---|---|---|---|---|
| `EnableTwoFactorAsync` (`564-647`) | Rotated (`626`) | Other sessions revoked (`revokeOtherSessions: true` on `RenewAsync`/`SignInSessionAsync`) | **Yes** (`642`) | **Yes** (`642`) |
| `ConfirmTwoFactorReplacementAsync` (`686-771`) | Rotated (`746`) | Deleted (`758-760`) | **No** (`SignOutAsync` at `766`) | No new ticket |
| `DisableTwoFactorAsync` (`773-828`) | Rotated (`814`) | Deleted (`815-817`) | **No** (`SignOutAsync` at `823`) | No new ticket |
| `RegenerateRecoveryCodesAsync` (`830-870`) | Rotated (`856`) | Other sessions revoked (`revokeOtherSessions: true` at `865`) | **Conditional** (`HttpContext != null` at `863`) | Preserves `currentHadMfa` (`855, 865`) |
| `PlatformAdminEnrollment` (`983-994`) | Current valid stamp | Not revoked | Restricted session (`isPersistent: false`) | **No** |

#### H.2 Proposed SQL Server Integration Tests (18 Cases — Fresh `DbContext` Assertions, No InMemory, No `Thread.Sleep`)
- **Security Stamp (5):** `StoreAsync_ValidSecurityStamp_PersistsSessionTicket`, `StoreAsync_MissingSecurityStampClaim_RejectsTicket`, `StoreAsync_DuplicateSecurityStampClaims_RejectsTicket`, `StoreAsync_StaleSecurityStamp_RejectsTicket`, `StoreAsync_InactiveUser_RejectsTicket`.
- **Roles & Scope (9):** `StoreAsync_ValidCustomerRoleAndStore_PersistsTicket`, `StoreAsync_ValidMerchantOwnerRoleAndStore_PersistsTicket`, `StoreAsync_ValidPlatformAdminWithoutStore_PersistsTicket`, `StoreAsync_MultipleDatabaseRoles_RejectsTicket`, `StoreAsync_PrincipalRoleDoesNotMatchDatabaseRole_RejectsTicket`, `StoreAsync_UnknownRole_RejectsTicket`, `StoreAsync_MissingOrDuplicateRoleClaims_RejectsTicket`, `StoreAsync_TenantUserMissingStoreClaim_RejectsTicket`, `StoreAsync_PlatformAdminWithStoreClaim_RejectsTicket`.
- **Lifecycle Compatibility (4):** `CustomerRegistration_AutoSignIn_PersistsSessionTicket`, `StandardLogin_PersistsSessionTicket`, `MfaLogin_PersistsSessionTicket`, `PlatformAdminEnrollmentSession_RemainsSupported`.
- **MFA Lifecycle (4):** `EnableTwoFactor_ReissuesMfaVerifiedSession`, `ConfirmTwoFactorReplacement_RevokesSessionsAndSignsOut`, `DisableTwoFactor_RevokesSessionsAndSignsOut`, `RegenerateRecoveryCodes_ReissuesSessionAndPreservesMfaState`.

---

### Section I — Final Consolidated Engineering Decision Matrix

This matrix is the **single authoritative reference** for current decisions across Phases 7.0–7.0.6.

| Finding / Item | Current Direction | Priority | Evidence Status | Owner Approval | Implementation Status |
|---|---|---|---|---|---|
| `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) | **Recommended** (Direction 2 + Option 1) | P1-A | Source & schema verified (`Not Verified` on populated rows) | `Pending Owner Approval` | `Not Implemented` |
| `SessionTickets.StoreId -> Stores.Id` (`NoAction`) | **Recommended** (Option 1 + App invariant) | P1-A | Source & schema verified | `Pending Owner Approval` | `Not Implemented` |
| `AspNetUsers.StoreId -> Stores.Id` (`Restrict`) | **Recommended** (Option 1; nullable for `PlatformAdmin`) | P1-A | Source & schema verified | `Pending Owner Approval` | `Not Implemented` |
| **Option 1** (`Direction 2` Scoped User Revalidation + direct FKs + strict `NameIdentifier`/`store_id`/`SecurityStamp`/`RoleClaimType` + DB single-role check) | **Recommended** (consistency verified at revalidation; non-atomic TOCTOU documented) | P1-A | Source verified (`18+4` tests designed) | `Pending Owner Approval` | `Not Implemented` |
| **Option 2** (`AK_AspNetUsers_StoreId_Id` composite FK on nullable `StoreId`) | **Not Approved** (EF Core 10 non-nullable key blocker; `ScopeId` requires ADR) | Deferred | EF Core 10 `Property.cs` + SQL `MATCH SIMPLE` verified | `Deferred ADR` | `Not Implemented` |
| `IX_SessionTickets_UserId` | **Recommended** (high operational priority; not FK-required) | P1-A | `SHOWPLAN_TEXT` Estimated Plan only (`Pending Engineering Evidence` for runtime) | `Pending Owner Approval` | `Not Implemented` |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) | **Recommended** (product archival lifecycle) | P1-B | Source & schema verified | `Pending Owner Approval` | `Not Implemented` |
| `IX_CartItems_StoreId_ProductId` | **Recommended** (conditional on FK / workload) | P1-B | `SHOWPLAN_TEXT` Estimated Plan only | `Pending Owner Approval` | `Not Implemented` |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) | **Recommended** (gated on `CheckoutService` reorder) | P2 | Source & schema verified | `Pending Owner Approval` | `Not Implemented` |
| `CheckoutService` statement reorder (`SaveChangesAsync` before `ExecuteUpdateAsync`) | **Recommended** (same `ReadCommitted` `tx`) | P2 | Source verified (`6` SQL tests designed) | `Pending Owner Approval` | `Not Implemented` |
| Cancellation-safe `tx.RollbackAsync` (bounded non-request token) | **Recommended** | P2 | Source verified (`CheckoutService.cs:252`) | `Pending Owner Approval` | `Not Implemented` |
| `IX_CheckoutRequests_StoreId_OrderId` & `IX_AspNetUsers_StoreId` | **Optional Optimization** | P3 | `SHOWPLAN_TEXT` Estimated Plan only (`Unverified Workload Assumption`) | `Pending Owner Approval` | `Not Implemented` |
| Remove redundant `AK_OrderItems_StoreId_Id` | **Optional Optimization** | P3 | Schema verified (`OrderConfiguration.cs:99`) | `Pending Owner Approval` | `Not Implemented` |

---

### Section J — Reproducible Read-Only SQL Diagnostics

Executed on local SQL Server `Ayhm` (`MSSQL17.MSSQLSERVER`), database **`RetailFlowProduct`** (`Development`). All queries are **SELECT-only**, produce aggregated counts only (zero PII/secrets), resolve role names from `AspNetRoles`, and parameterize `@RoleClaimType` from `IdentityOptions.ClaimsIdentity.RoleClaimType` (`http://schemas.microsoft.com/ws/2008/06/identity/claims/role`):

```sql
DECLARE @RoleClaimType nvarchar(256) = N'http://schemas.microsoft.com/ws/2008/06/identity/claims/role';

-- 1. User counts by StoreId
SELECT StoreId, COUNT(*) AS UserCount FROM AspNetUsers GROUP BY StoreId ORDER BY StoreId;

-- 2-14. Aggregated Identity, Role, Claim, and SessionTicket diagnostics
SELECT
  (SELECT COUNT(*) FROM AspNetUsers) AS TotalUsers,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'PlatformAdmin') AS PlatformAdminCount,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'Customer') AS CustomerCount,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'MerchantOwner') AS MerchantOwnerCount,
  (SELECT COUNT(*) FROM AspNetUsers u WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles ur WHERE ur.UserId = u.Id)) AS UsersWithZeroRoles,
  (SELECT COUNT(*) FROM (SELECT UserId FROM AspNetUserRoles GROUP BY UserId HAVING COUNT(*) > 1) t) AS UsersWithMultipleRoles,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name NOT IN ('PlatformAdmin','MerchantOwner','Customer')) AS UsersWithUnsupportedRole,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'PlatformAdmin' AND u.StoreId IS NOT NULL) AS PlatformAdminWithStoreId,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name IN ('Customer','MerchantOwner') AND u.StoreId IS NULL) AS TenantUsersWithNullStoreId,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE u.IsActive = 0) AS InactiveUsersWithSessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE ISNULL(st.StoreId, '00000000-0000-0000-0000-000000000000') <> ISNULL(u.StoreId, '00000000-0000-0000-0000-000000000000')) AS SessionStoreMismatchCount,
  (SELECT COUNT(*) FROM SessionTickets st WHERE NOT EXISTS (SELECT 1 FROM AspNetUsers u WHERE u.Id = st.UserId)) AS OrphanSessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st WHERE st.UserId = '00000000-0000-0000-0000-000000000000') AS GuidEmptySessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE u.StoreId IS NOT NULL AND st.StoreId IS NULL) AS TenantSessionTicketsWithNullStoreId,
  (SELECT COUNT(*) FROM AspNetUserClaims WHERE ClaimType = @RoleClaimType) AS UserClaimsWithRoleClaimType,
  (SELECT COUNT(*) FROM AspNetRoleClaims WHERE ClaimType = @RoleClaimType) AS RoleClaimsWithRoleClaimType,
  (SELECT COUNT(*) FROM (SELECT RoleId FROM AspNetRoleClaims WHERE ClaimType = @RoleClaimType GROUP BY RoleId) t) AS RolesWithExtraRoleClaims;
```

- **Observed Result on `RetailFlowProduct`:** All counts = `0` (`AspNetRoles` = `3`: `Customer`, `MerchantOwner`, `PlatformAdmin`). Classified as **`Not Verified — No Representative Rows`**.

---

# PART III — Phase 7.1 Implementation Readiness & Execution Sequencing

> **Consolidated from:** `Phase-7.1-Implementation-Readiness-Reviewed(3).md`.
> **Note:** The reviewed plan is included in full. The owner later authorized Gate T0 / WP-00 only; this subsequent authorization supersedes the plan's earlier pending status for Gate T0 alone.

## Phase 7.1 — Implementation Readiness & Execution Sequencing

- **Project:** RetailFlow
- **Repository:** `ayhm325/RetailFlow`
- **Local Worktree:** `C:\Users\ayhm3\source\RetailFlow`
- **Reviewed Remote Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Framework:** .NET 10 / ASP.NET Core Identity 10 / EF Core `10.0.15` / SQL Server
- **Task Tier:** Tier 3 — Identity, tenant isolation, transaction/concurrency, and database migrations
- **Document Status:** `ENGINEERING PLAN REVIEWED — READY FOR OWNER GATE DECISIONS`
- **Implementation Approval:** `NOT GRANTED`
- **Target-Environment Deployment Approval:** `NOT GRANTED`
- **Last Review:** 28 November 2026

> This document is an implementation specification and approval map. It does not claim that proposed code, tests, or migrations already exist or have passed. Each implementation package remains blocked until its named gate is explicitly approved. Gate E is always a separate approval for a specific target environment and migration set.

---

### 1. Executive Summary

Phase 7.1 converts the verified Phase 7.0 relationship audit into a dependency-ordered execution plan. The plan contains **9 core Work Packages** (`WP-00`, `WP-01`, `WP-02`, `WP-03`, `WP-04`, `WP-06A`, `WP-05`, `WP-06B`, `WP-05M`), **2 deferred optional packages** (`WP-07`, `WP-08`), **3 ordered EF Core migrations** (`M1`, `M2`, `M3`), independent approval gates (`Gate T0`, `Gate A1–A4`, `Gate B`, `Gate C1–C3`, `Gate D`, `Gate E`), and **72 planned functional/security/migration acceptance scenarios**:

- 33 Identity, claims, role, and session lifecycle scenarios.
- 2 Cart archive and referential-integrity scenarios.
- 13 Checkout transaction, lease, concurrency, and failure scenarios.
- 24 migration and migration-chain scenarios.

The 72 scenarios are a **planned acceptance matrix**. Their presence here is not evidence that matching xUnit methods already exist or have passed. The implementation agent must map each scenario to existing tests, reuse or refactor where appropriate, add only missing coverage, and report actual RED/GREEN evidence against the exact commit.

#### Stop-the-line prerequisite discovered in the actual test fixture

`CatalogSqlTestFixture` in `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` currently:

1. Reads the general application variables `RETAILFLOW_CONNECTION` and `ConnectionStrings__RetailFlow`.
2. Falls back locally to `Server=.;Database=RetailFlowProduct;...`.
3. Calls `Database.MigrateAsync()` in `InitializeAsync()`.
4. Does not provision/drop a unique database in the fixture lifecycle; `DisposeAsync()` disposes the `WebApplicationFactory`, while `DeleteStoresAsync()` deletes only the rows associated with explicitly supplied store IDs.

The current `.github/workflows/ci.yml` separately provisions an ephemeral SQL Server Docker container and deletes that container at the end of the CI job. That CI-level isolation is verified and must be preserved. The local fallback, however, can target a persistent developer `RetailFlowProduct` database. **No Phase 7 integration/migration test may be run locally until `WP-00` establishes a test-only connection and disposable database isolation.**

#### Execution order at a glance

1. Approve and implement `WP-00` test-database isolation (`Gate T0`).
2. Approve the architecture decisions (`Gate A1–A4`) relevant to the selected workstream.
3. Approve implementation for Identity (`Gate B`) or Checkout (`Gate D`) separately.
4. Create and validate migrations only on disposable SQL Server databases (`Gate C1–C3`).
5. Run target-only prechecks, obtain a separate `Gate E` approval naming the environment/binary/migrations, then deploy.

---

### 2. Baseline, Evidence, and Source-of-Truth Rules

#### 2.1 Baseline

- The code reviewed through the GitHub repository connector is from remote `main` at `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`.
- The user-provided Phase 7.1.4 report states the local worktree was on `main` at the same baseline, with local documentation changes only. That local `git status` was **reported by the user/agent and was not independently executed by this review**.
- Before every implementation package, the coding agent must inspect the actual local worktree, confirm its `HEAD`, preserve unrelated modifications, and stop on source drift. The remote source baseline is not a substitute for checking local files.

#### 2.2 Actual source reviewed

The following files were inspected on the remote baseline; file links are pinned to the reviewed commit:

| Area | Actual source files | Verified observation |
|---|---|---|
| Ticket/session lifecycle | [`SqlSessionTicketStore.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs), [`RetailFlowCookieEvents.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs), [`ProductHostExtensions.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs) | `ITicketStore` is singleton; scoped Identity accessor exists; `StoreAsync` does not establish scope or revalidate the user; claim parsing has permissive fallbacks; cookie validation has deliberate branches that skip Security Stamp validation. |
| Identity and roles | [`DependencyInjection.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/DependencyInjection.cs), [`ScopedUserStore.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs), [`AuthService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/AuthService.cs), [`RetailFlowClaimsPrincipalFactory.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs) | Custom `ScopedUserStore` is registered; no custom `ScopedRoleStore` is registered; role resolution currently prioritizes roles instead of rejecting multiple role memberships. |
| Relational model | [`IdentityConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs), [`CartConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs), [`CheckoutRequestConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs), [`OrderConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/OrderConfiguration.cs), [`RetailFlowDbContext.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/RetailFlowDbContext.cs) | Existing principal alternate keys exist; the three candidate relationships from Phase 7.0 are still absent from the model. |
| Checkout and maintenance | [`CheckoutService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Orders/CheckoutService.cs), [`MaintenanceBackgroundService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs), [`CheckoutRequest.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Domain/Orders/CheckoutRequest.cs) | `CheckoutRequest` completion is fenced by `ClaimToken`/status/lease; the current completion update sets `OrderId` before the new `Order` is saved; rollback currently receives the HTTP request cancellation token. |
| Test infrastructure | [`PublicStoreCatalogIntegrationTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs), [`CheckoutIdempotencyExpirationTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs), [`CheckoutLeaseAndCookieScopeTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/CheckoutLeaseAndCookieScopeTests.cs) | The SQL fixture's local fallback can target the persistent development database. Existing tests already use `DbTransactionInterceptor` for commit-failure/acknowledgement simulations; no production transaction-fault hook is present. |
| CI SQL lifecycle | [`.github/workflows/ci.yml`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/.github/workflows/ci.yml) | CI starts an ephemeral SQL Server Docker container and removes it with an `if: always()` cleanup step. Its current test connection still uses the `RetailFlowProduct` database inside that ephemeral container. |

#### 2.3 Database audit evidence (Phase 7.0)

The Phase 7.0 read-only audit reports:

- EF runtime model: 26 entity types, 28 foreign keys, 8 alternate keys, zero shadow foreign keys, and one shadow `FulfillmentAttemptItem.RowVersion` property.
- Local development database `RetailFlowProduct` on SQL Server instance `Ayhm`: 28 physical foreign keys; all enabled and trusted; exact 28:28 parity with the EF model.
- Seven existing cascade relationships (six ASP.NET Identity child relationships plus `Carts -> CartItems`); the remaining 21 are `NO_ACTION`/EF `Restrict`.
- The audited database contained no representative user/transactional rows (the eight seeded currencies were present). Therefore, all zero-result orphan checks are **`Not Verified — No Representative Rows`**. They do not demonstrate populated-data integrity and cannot replace target-environment prechecks.
- `SessionTickets.UserId` currently lacks a dedicated index although session revocation deletes tickets by `UserId`.

Source: `Part II.4 — Phase 7.0 Relationship & Referential Integrity Audit in this pack`, especially Sections 3–8 and 10–13. The audit was read-only; its database observations apply only to the named local development database at the audit time.

#### 2.4 Evidence classification

- **Verified Fact:** Directly observed in the pinned production/test source or in the Phase 7.0 evidence report.
- **Recommendation:** A proposed engineering direction supported by the reviewed code and official documentation; still subject to the relevant owner gate.
- **Owner Decision:** A product/security/operational risk acceptance that cannot be silently decided by the implementer.
- **Unverified:** Requires local worktree, populated target data, a test run, or environment evidence not available in this review.

---

### 3. Engineering Decisions and Required Owner Decisions

#### A1 — Identity scope inside the singleton ticket-store boundary

**Recommendation:** Use Direction 2. `SqlSessionTicketStore` remains singleton, but each operation that needs Identity data creates a child DI scope, sets the scoped `IIdentityLookupScopeAccessor` to `ForPlatform()` or `ForStore(storeId)`, and only then resolves/uses `UserManager<RetailFlowIdentityUser>` and the scoped store. Do not inject scoped services into the singleton or query `RetailFlowDbContext` without a verified scope where Identity policy requires one.

#### A2 — Claims, role membership, and TOCTOU policy

**Recommendation:** Fail closed on malformed, missing, duplicated, or contradictory identity data. Validate against both the ticket and persisted SQL Server state:

- Exactly one non-empty `NameIdentifier` GUID.
- For `Customer`/`MerchantOwner`, exactly one valid non-empty `store_id`; for `PlatformAdmin`, no `store_id` and persisted `StoreId == NULL`.
- Exactly one supported persisted role membership, matching exactly one role claim using the active `IdentityOptions.ClaimsIdentity.RoleClaimType`.
- The active `IdentityOptions.ClaimsIdentity.SecurityStampClaimType` is present exactly once and matches the persisted security stamp.
- The user exists, is active, and is still in the same store/Platform scope.
- Unknown roles must not receive Customer session lifetimes. Both `StoreAsync` and `RenewAsync` must use the same strict validation path.

Reserve `RoleClaimType` for role membership. Guard both user-claim writes and role-claim writes so a user/role claim cannot impersonate a membership claim. Register the custom role store explicitly and prove through DI that `RoleManager.AddClaimAsync` reaches it. Existing database claim collisions must be detected and cause fail-closed ticket issuance.

**Owner Decision A2-D1 — Single-role cardinality enforcement:** `AspNetUserRoles` is structurally a many-to-many Identity table. Code can reject additional role assignments and ticket issuance can reject multi-role users, but out-of-band SQL/admin writes and concurrent writes can bypass an application-only guard. Decide whether to add a database uniqueness constraint/index on `AspNetUserRoles.UserId` (only if no user may ever legitimately have multiple roles) or accept application enforcement plus fail-closed detection. No new unique database constraint is authorized by this plan until this decision is approved and separately modeled/tested.

**Owner Decision A2-D2 — Session-store TOCTOU:** User and security-stamp verification followed by session-ticket persistence is not an atomic guarantee against a concurrent security change. Eligible protected cookie paths call Identity's Security Stamp validation; the current cookie-event branches for public/unscoped or scope-mismatch requests intentionally skip that validator, so do not describe `ValidationInterval = TimeSpan.Zero` as validation on every request. Choose either:

1. Accept the residual race with explicit documentation and rely on the next eligible scoped authorization path to reject a stale principal; or
2. Commission a separate design for stronger serialization/locking around membership/security-stamp changes and session issuance.

The plan recommends documenting the bounded residual rather than introducing speculative locking. This decision must be explicit before Gate B implementation.

#### A3 — Cart/product composite FK

**Recommendation:** `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` with `DeleteBehavior.Restrict` and `IX_CartItems_StoreId_ProductId`. `Products` already has `AK_Products_StoreId_Id`. Restrict preserves cart rows when products are archived and avoids a cascade path through `Stores -> Carts -> CartItems`.

#### A4 — Checkout transaction ordering and rollback

**Recommendation:** Preserve the single `ReadCommitted` transaction and lease fencing, but save the new `Order`, `OrderItems`, inventory reservation changes, and cart deletions before updating the `CheckoutRequest` to `Completed` with its `OrderId`. Keep the final `ExecuteUpdateAsync` predicate fenced by claim ID, claim token, status, and unexpired lease. A zero-row result must roll back all preceding writes with a bounded token independent from the HTTP cancellation token, then reconcile in a genuinely fresh DI scope/`DbContext`.

#### Migration ordering

The migration aliases are intentionally `M1 -> M2 -> M3` and must be scaffolded serially on the same branch/snapshot in that order. Do not generate migrations concurrently against divergent snapshots. M1, M2, and M3 each require their own migration tests and target deployment approval.

#### Deferred items

- **Option 2 — `AK_AspNetUsers_StoreId_Id`:** Not approved. A nullable `StoreId` for PlatformAdmin makes the proposed key design non-trivial and requires a separate ADR if revisited.
- **WP-07:** Optional indexes remain deferred until query workload/Query Store evidence supports them.
- **WP-08:** Removal of `AK_OrderItems_StoreId_Id` remains deferred; no cleanup is bundled into these integrity/security changes.

---

### 4. Work Package Definitions

#### WP-00 — SQL Integration Test Isolation (Mandatory Prerequisite)

| Field | Content |
|---|---|
| **Objective** | Make every Phase 7 SQL integration/migration test target an explicitly provisioned disposable SQL Server database, never a developer or production Product database by accidental fallback. |
| **Actual Evidence** | `CatalogSqlTestFixture` in `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs`: uses `RETAILFLOW_CONNECTION`, then `ConnectionStrings__RetailFlow`, then falls back to `Server=.;Database=RetailFlowProduct`; `InitializeAsync()` runs `Database.MigrateAsync()`; `DisposeAsync()` only disposes the host; no unique DB is dropped. `.github/workflows/ci.yml` currently provisions an ephemeral SQL Server Docker container and removes it at job end. |
| **Proposed Changes** | (1) Remove fallback to general application connection variables and the local `RetailFlowProduct` default. (2) Require both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE`. Parse the connection with `Microsoft.Data.SqlClient.SqlConnectionStringBuilder`; require `InitialCatalog == master` and compare `DataSource` against the explicitly configured expected value using a documented normalization rule. Missing/mismatched expected DataSource must fail fast; do not infer that a server is safe merely because its catalog is `master`. The SQL principal must have only the permissions needed to create/drop databases on the dedicated test SQL Server. (3) Generate a random, allow-listed database name per fixture instance (for example `RetailFlowTest_<guid>`); verify the name against a strict identifier pattern, create it from `master`, and record explicit ownership only after successful creation. Never drop a database merely because its name has the expected prefix. (4) Build a second connection string whose initial catalog is that owned database; inject it into every fixture `DbContext`, `WebApplicationFactory`, hosted service, and test helper. (5) On disposal, stop/dispose the host and contexts first, clear only the owned database connection pool as appropriate, then from `master` execute `ALTER DATABASE [owned-name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE` and `DROP DATABASE [owned-name]` in one autocommit batch. Never use a caller-supplied DB name for destructive cleanup; SQL Server requires `DROP DATABASE` outside an explicit/implicit transaction. (6) Configure CI to pass the test-only `master` connection while retaining its ephemeral SQL Server container lifecycle. Keep the CI migration smoke-test DB separate from each xUnit fixture DB. (7) Migration tests use separately owned disposable databases at exact predecessor states; tests must not share partially migrated state or run concurrently against the same migration DB. (8) Fail fast when the test connection or expected DataSource is absent, the actual DataSource differs from the explicitly configured expected value, or the initial catalog is not `master`. Never log credentials/connection strings. |
| **Expected Files** | `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` (fixture), migration-test fixture/helper files as identified locally, `.github/workflows/ci.yml`. |
| **Database Impact** | Test infrastructure only. Creates/drops uniquely named disposable test databases. No Product/development/production database schema or data is to be modified by this package. |
| **Dependencies** | `Gate T0` before any Phase 7 SQL integration/migration test is run locally. The current ephemeral CI SQL Server container is retained. |
| **Risk** | **Critical** — the current local fallback can migrate a persistent developer database. |
| **Verification** | Eight harness checks (separate from the 72 functional scenarios): (1) missing test connection fails fast; (2) missing or mismatched expected DataSource fails fast; (3) any initial catalog other than `master` (including Product/production) is rejected; (4) fixture creates a uniquely named database from `master`; (5) concurrent fixtures use distinct names; (6) all host/DbContext/worker connections resolve to the owned database (`SELECT DB_NAME()`); (7) disposal drops only the database actually created by that fixture and leaves unrelated databases untouched; (8) failed initialization cleans up only a database this fixture successfully created. Also verify migration-test databases are independently created at the correct predecessor migration. |
| **Acceptance Criteria** | No test path can silently fall back to `RetailFlowProduct` or a runtime app connection; every application/test context uses only the fixture-owned database; the fixture can drop only a database it created and owns; parallel fixture instances do not share a database; CI still starts/stops its ephemeral SQL Server; the Product migration smoke test is separate from xUnit fixture DBs; migration tests can create predecessor-state DBs independently. |
| **Rollback** | Revert only test-fixture/CI test-isolation changes. Do not restore the unsafe local fallback. If CI provisioning fails, stop tests and repair provisioning; do not point tests at Product DB. |
| **Owner Approval** | **Required — Gate T0** (test harness + CI configuration only; no production code/database authorization). |
| **Evidence Gaps** | Local Windows SQL Server permission model and cleanup behavior must be validated by the coding agent. CI service/container execution must be checked after the change. |

#### WP-01 — Identity Scope & Session Issuance

| Field | Content |
|---|---|
| **Objective** | Establish the verified Identity scope in the ticket store's child DI scope before any scoped Identity lookup. |
| **Actual Evidence** | `ProductHostExtensions.cs` registers `ITicketStore` as Singleton; `DependencyInjection.cs` registers `IIdentityLookupScopeAccessor` as Scoped; `ScopedUserStore.RequireCurrentScope()` rejects an unset scope. `SqlSessionTicketStore.StoreAsync()` currently uses a child scope but resolves `RetailFlowDbContext` directly and inserts a ticket without setting the Identity scope or resolving/revalidating the user. |
| **Proposed Changes** | Parse the canonical principal identity first; establish `ForPlatform()`/`ForStore(storeId)` in the child scope; resolve `UserManager<RetailFlowIdentityUser>` only after setting scope; verify user existence, `IsActive`, persisted StoreId, persisted supported role, and security stamp before storing. Reuse the same strict validation helper in `RenewAsync` so renewal cannot extend a ticket that no longer matches persisted identity state. Keep ticket persistence and validation inside the scoped boundary; log only safe reason categories. |
| **Expected Files** | `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs`; tests in Identity integration test files identified from the actual local tree. |
| **Database Impact** | No migration. Read-only user/role validation plus existing `SessionTickets` insert/update/delete. |
| **Dependencies** | `WP-00`, `Gate A1`, `Gate A2` and explicit TOCTOU decision A2-D2; `Gate B` for implementation. Coordinate with WP-02. |
| **Risk** | **High** — affects all session issuance and renewal paths. |
| **Tests** | Section 7.1: child-scope #24; session lifecycle #25–#33; invalid identity/session cases #1–#23. |
| **Acceptance Criteria** | Scope is set before `UserManager` access; invalid/missing/deleted/inactive/moved users and stale stamps are rejected; renewal cannot extend invalid sessions; all 33 Identity scenarios pass with fresh-context persistence assertions; existing PlatformAdmin enrollment and MFA session behavior remains intact. |
| **Rollback** | Revert the `SqlSessionTicketStore` implementation only after verifying no schema dependency was introduced. |
| **Owner Approval** | **Required** (`Gate A1` + approved `Gate A2-D2` + `Gate B`). |
| **Evidence Gaps** | Runtime tests and local Identity integration fixture compatibility. |

#### WP-02 — Identity Claims, Role Store & Security Validation

| Field | Content |
|---|---|
| **Objective** | Enforce a single canonical role-membership claim and fail-closed validation of persisted Identity state. |
| **Actual Evidence** | `SqlSessionTicketStore` falls back to `Guid.Empty` for invalid/missing NameIdentifier, maps invalid `store_id` to null, and defaults unknown roles to Customer lifetimes. `AuthService.ResolveSingleStoreRole()` returns a preferred role rather than rejecting multi-role membership. `ScopedUserStore.AddClaimsAsync`/`ReplaceClaimAsync` enforce scope but do not reserve the configured `RoleClaimType`. DI registers `ScopedUserStore` but no custom `IRoleStore`/`ScopedRoleStore`. |
| **Proposed Changes** | (1) Enforce exact claim cardinality and role/DB parity using configured Identity claim-type options rather than hard-coded claim-type assumptions. (2) Make `GetLifetimes` fail closed for zero, multiple, or unsupported roles. (3) Change `ResolveSingleStoreRole` to reject multiple distinct persisted roles rather than prioritize one. (4) Guard every `ScopedUserStore` user-claim mutation path (`AddClaimsAsync`, `ReplaceClaimAsync`, `RemoveClaimsAsync`, and `RemoveClaimAsync`) against the reserved role claim type; do not leave a mutation-method bypass. Guard role-claim add/remove paths in `ScopedRoleStore` as well. (5) Add `ScopedRoleStore : RoleStore<RetailFlowIdentityRole, RetailFlowDbContext, Guid>` (confirm the exact generic signature against the installed Identity EF package) and guard role-claim Add/Remove mutations. Register with `.AddRoleStore<ScopedRoleStore>()` after `AddEntityFrameworkStores`. (6) Prove DI resolution and `RoleManager.AddClaimAsync` dispatch route through the custom store. (7) Detect pre-existing role-type collisions on ticket issue/renewal. Document that direct SQL and external administrative tooling bypass application store guards. (8) Implement the approved A2-D1 role-cardinality decision; do not add an unapproved unique index. |
| **Expected Files** | `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs`, `src/RetailFlow.Infrastructure/Identity/AuthService.cs`, `src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs`, new `src/RetailFlow.Infrastructure/Identity/ScopedRoleStore.cs`, `src/RetailFlow.Infrastructure/DependencyInjection.cs`, related Identity tests. |
| **Database Impact** | None by default. Any DB-level unique role-membership constraint requires a separate Gate A2-D1 approval, EF model design, migration, and dedicated migration tests. |
| **Dependencies** | `WP-00` + `WP-01` + `Gate A2` + `Gate B`; the A2-D1 database decision must be settled before implementation if a DB constraint is selected. |
| **Risk** | **High** — incorrect claim composition can become privilege/tenant-context confusion. |
| **Tests** | Section 7.1 scenarios #1–#23 plus lifecycle #25–#33; #21 verifies DI and `RoleManager` dispatch. |
| **Acceptance Criteria** | All 33 Identity scenarios pass on isolated SQL Server; custom `IRoleStore<RetailFlowIdentityRole>` resolves to `ScopedRoleStore`; RoleManager reaches guard; single-role and role-claim collision cases fail closed; no MFA/session lifecycle regression. |
| **Rollback** | Revert custom store, claim guards, and Identity registration; preserve any separately approved schema migration rollback ordering. |
| **Owner Approval** | **Required** (`Gate A2` + `Gate B`). |
| **Evidence Gaps** | Installed package generic constraints and actual local DI graph must be compiled and tested; no success claim before runtime verification. |

#### WP-03 — Session Referential Integrity (`M2`)

| Field | Content |
|---|---|
| **Objective** | Enforce physical ownership/reference integrity for Identity users and session tickets. |
| **Actual Evidence** | `IdentityConfiguration.cs` currently configures `AspNetUsers` and `SessionTickets` without the candidate Store FKs, `SessionTickets.UserId` FK, or `IX_SessionTickets_UserId`. Existing Phase 7.0 EF/SQL inventory confirms the candidate relationships are absent. |
| **Proposed Changes** | Add `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) plus `IX_SessionTickets_UserId`; add nullable `SessionTickets.StoreId -> Stores.Id` (`NoAction`); add nullable `AspNetUsers.StoreId -> Stores.Id` (`Restrict`). Use normal trusted constraint creation (`WITH CHECK` semantics); do not use `NOCHECK`. Separate FKs do **not** enforce `SessionTicket.StoreId == AspNetUser.StoreId`; that remains an application invariant validated by WP-01. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs`, M2 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, migration integration tests. |
| **Database Impact** | Three FKs and one nonclustered `SessionTickets.UserId` index. SQL Server `MATCH SIMPLE` allows nullable StoreId rows, preserving PlatformAdmin's `NULL` StoreId. |
| **Dependencies** | `WP-00`, WP-01, WP-02, `Gate C2`; scaffold only after M1 has been created/validated in the same migration chain. Target deployment requires a separate `Gate E`. |
| **Risk** | **Medium** — existing orphan data or old application behavior may block migration. |
| **Tests** | Section 7.4 M2 scenarios #55–#63. |
| **Acceptance Criteria** | All nine M2 scenarios pass on a disposable DB; PlatformAdmin null StoreId remains valid; hard-delete cascade semantics verified; all three FKs are enabled and trusted; failure scenarios leave no partial/untrusted FK or advanced migration history. |
| **Rollback** | Apply M2 `Down()` only under an approved target rollback plan; verify app compatibility and ticket/user effects first. |
| **Owner Approval** | **Required** (`Gate C2` for creation/disposable validation; `Gate E` separately for target deployment). |
| **Evidence Gaps** | Populated target anti-join results; the local audit database had no representative user/session rows. |

#### WP-04 — Cart/Product Store Integrity (`M1`)

| Field | Content |
|---|---|
| **Objective** | Enforce `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` using `Restrict` and a supporting index. |
| **Actual Evidence** | `CartConfiguration.cs` has no Product FK; `ProductConfiguration.cs` defines `AK_Products_StoreId_Id`. `MerchantCatalogService` archives products rather than hard-deleting them; `CartService` marks archived products unavailable and Checkout rejects unavailable items. |
| **Proposed Changes** | Add the composite FK with `DeleteBehavior.Restrict` and `IX_CartItems_StoreId_ProductId`. Keep existing `CartItems -> Carts` cascade unchanged. Do not cascade Product deletion into CartItems. Generate M1 and review the generated DDL/SQL before applying it to a disposable DB. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs`, M1 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, cart/migration tests. |
| **Database Impact** | One composite FK (`NO_ACTION`) plus one nonclustered index on `(StoreId, ProductId)`. |
| **Dependencies** | `WP-00`, `Gate A3`, `Gate C1`; M1 must be the first migration in the Phase 7 migration sequence. Target deployment requires prechecks and a separate `Gate E`. |
| **Risk** | **Low–Medium** — migration can fail if existing rows are orphaned/cross-store; precheck/drain window required. |
| **Tests** | Section 7.2 #34–#35 and Section 7.4 M1 #49–#54. |
| **Acceptance Criteria** | Cart archive behavior is preserved; cross-store/missing Product references fail at SQL Server; all six M1 scenarios pass; FK is enabled and trusted; failed upgrade leaves no partial constraint/history state. |
| **Rollback** | M1 `Down()` drops only the new FK and index. Check compatibility before rollback. |
| **Owner Approval** | **Required** (`Gate A3` + `Gate C1` for creation/testing; `Gate E` separately for target deployment). |
| **Evidence Gaps** | Populated target anti-join counts; local database had no CartItems rows. |

#### WP-06A — Checkout Mutation/Fencing Audit (Read-only; Complete)

| Field | Content |
|---|---|
| **Objective** | Inventory all mutation and cleanup paths for `CheckoutRequests` before changing transaction behavior. |
| **Actual Evidence** | Six source paths are recorded below. `MarkCompleted`/`MarkFailed` Domain methods have no callers in the reviewed baseline; repository scan reported no raw SQL or tracked updates mutating `CheckoutRequests`. |
| **Proposed Changes** | None. This package is a read-only source audit. Re-run the inventory if local source differs from the pinned baseline. |
| **Expected Files** | No production files. This document records the evidence. |
| **Database Impact** | None. |
| **Dependencies** | Complete; precedes Gate A4. |
| **Risk** | Low as a read-only activity; findings feed a Critical-risk change. |
| **Tests** | Informs WP-06B; no test claim is made by the audit itself. |
| **Acceptance Criteria** | All six mutation paths and their independent predicates/rows-affected meaning are reviewed against local source before WP-05. |
| **Rollback** | N/A. |
| **Owner Approval** | Not required for read-only audit. |
| **Evidence Gaps** | Local-source drift must be checked before implementation. |

##### 4.1 CheckoutRequest mutation inventory (six paths)

1. **Initial claim insert** — `CheckoutService.AcquireOrClassifyAsync`: insert pending claim under the unique `(StoreId, CustomerId, IdempotencyKey)` key, then detach/retain stable claim identity.
2. **Expired-retention reclaim** — `ExecuteUpdateAsync` fenced by ID, prior `ClaimToken`, retention expiry and lease/status conditions; one affected row means the new generation won.
3. **Lease recovery** — `ExecuteUpdateAsync` fenced by ID/token and expired `InProgress` lease or failed state; one affected row means recovery succeeded.
4. **Completion** — current `CheckoutService` updates OrderId/status under ID + ClaimToken + `InProgress` + unexpired lease. Current code executes this update before `SaveChangesAsync` inserts the Order; WP-05 reverses that write order within the same transaction.
5. **Failure marking** — `ExecuteUpdateAsync` fenced by claim ID + ClaimToken + `InProgress`; do not overwrite another worker's claim.
6. **Maintenance cleanup** — `ExecuteDeleteAsync` restricted to expired candidate IDs and non-active/expired-lease states.

#### WP-05 — Checkout Transaction Reordering & Rollback Safety (Code Only)

| Field | Content |
|---|---|
| **Objective** | Make Order creation and CheckoutRequest completion FK-safe and transactionally consistent while preserving lease fencing and idempotency outcomes. |
| **Actual Evidence** | `CheckoutService` begins a `ReadCommitted` transaction, then currently `ExecuteUpdateAsync` sets `CheckoutRequest.OrderId` before `SaveChangesAsync` inserts `Order`/`OrderItems`; the lost-lease branch calls `RollbackAsync(cancellationToken)` with the HTTP token. `DependencyInjection.cs` configures `UseSqlServer(connectionString)` without `EnableRetryOnFailure`. `ExecuteUpdateAsync` bypasses the ChangeTracker and executes immediately. |
| **Proposed Changes** | (1) Keep the explicit `ReadCommitted` transaction. (2) First `SaveChangesAsync` persists Order/OrderItems, tracked Inventory reservations, and CartItem removals inside the transaction. (3) Then execute the fenced `CheckoutRequest` completion update and require exactly one affected row. (4) If zero rows are affected, attempt bounded rollback using an independent timeout token not linked to the request cancellation token. (5) On rollback failure/timeout or commit uncertainty, dispose the transaction and reconcile through a fresh DI scope/DbContext. `RetailFlowDbContext` is constructor-injected and DI-scope-owned in the current service; `CheckoutService` must not dispose that borrowed context itself. Treat the original context as terminal after an uncertain/failed transaction and do not issue further queries or writes through it. If same-scope reuse cannot be excluded, detach/reconcile only affected tracked entities or propose a separately gated context-ownership design. (6) Do not use a stale ChangeTracker after rollback/uncertain outcome; avoid indiscriminate `ChangeTracker.Clear()` if unrelated tracked entities could exist. (7) Do not retry creating Orders/reservations before reconciliation. (8) If `EnableRetryOnFailure` is enabled in a future change, wrap the **entire** manually controlled transaction in `Database.CreateExecutionStrategy().ExecuteAsync`; do not enable retries as part of this package without a separate retry/idempotency analysis. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Orders/CheckoutService.cs`; checkout integration tests. No production `ICheckoutTransactionFaultHook` is proposed. |
| **Database Impact** | None in WP-05. M3 is a separate package after WP-06B. |
| **Dependencies** | `WP-00`, WP-06A, `Gate A4`, `Gate D`. |
| **Risk** | **Critical** — affects orders, reservations, cart state, and idempotency under contention/failure. |
| **Tests** | Section 7.3 #36–#48 (13 scenarios). |
| **Acceptance Criteria** | All 13 checkout scenarios pass; Order is inserted before `CheckoutRequest.OrderId` is set; all completion writes are atomic; lost lease rolls back Order/OrderItems/inventory/cart changes; cancellation does not cancel the independent rollback token; the service never disposes its DI-owned `RetailFlowDbContext` and never reuses a context after an uncertain outcome; unknown commit acknowledgement is reconciled without duplicate Order/reservation; no timing sleeps. |
| **Rollback** | Revert the CheckoutService code while M3 has not been applied. If M3 is already applied, use the approved deployment rollback sequence; do not run the old binary while the M3 FK is active. |
| **Owner Approval** | **Required** (`Gate A4` + `Gate D`). |
| **Evidence Gaps** | RED/GREEN and regression evidence from local isolated SQL Server tests. |

##### 4.2 Rollback, ChangeTracker, and uncertain outcomes

1. Stop further writes after the fencing failure or transaction failure.
2. Attempt `RollbackAsync` with a bounded token independent of the HTTP request token. The timeout budget is a bound on the attempt, not a guarantee that the server has rolled back.
3. Treat rollback failure/timeout as an uncertain outcome; do not assume database state from the exception alone.
4. Dispose the transaction. In the current design, `RetailFlowDbContext` is injected and owned by the request DI scope, so `CheckoutService` must not dispose it directly. Treat that context as terminal after rollback/uncertain outcome; do not issue further work through it. If same-scope reuse is possible, detach/reconcile only the affected Order/OrderItem/InventoryItem/CartItem graph (not unrelated tracked entities), or stop and request a separately approved context-ownership design. Never assume CLR entity state was reverted by SQL rollback.
5. Reconcile from a new DI scope and a fresh `DbContext`, with a bounded reconciliation timeout.
6. Return `Replayed`, `ConcurrentInFlight`, or a transient failure only after the persisted state has been classified. Never create a second Order or reservation before reconciliation.

#### WP-06B — Post-Implementation Checkout Verification

| Field | Content |
|---|---|
| **Objective** | Prove the WP-05 transaction behavior under deterministic lease contention, cancellation, rollback-interceptor failure, and post-commit acknowledgement loss. |
| **Actual Evidence** | `ICheckoutFinalizationHook` is called before `BeginTransactionAsync`; it cannot prove a lease was lost after the first transactional `SaveChangesAsync`. Existing `CheckoutIdempotencyExpirationTests` already defines `PostCommitExceptionInterceptor` and `CommitThrowingInterceptor` using `DbTransactionInterceptor`, and has a test `DbContext` interceptor-construction helper. |
| **Proposed Changes** | Use existing `ICheckoutFinalizationHook` only for the pre-transaction coordination scenarios #36–#41. For #42–#43, create a test-only `DbCommandInterceptor` that overrides both `ReaderExecutingAsync` and `NonQueryExecutingAsync`, filters for the exact final `UPDATE` targeting `CheckoutRequests`, and executes once. Inject it into the `RetailFlowDbContext` passed directly to `CheckoutService` using the same `DbContextOptionsBuilder.AddInterceptors` pattern already present in `CheckoutIdempotencyExpirationTests.CreateDbContextWithInterceptor`. The interceptor must first record that the first transactional `SaveChangesAsync` completed; then, using an independent connection/context with no shared transaction/interceptor, update the target claim's `ClaimToken` and lease generation using a compare-and-set predicate on claim ID, old token, and `InProgress` status, assert exactly one row changed, and only then allow the original fenced SQL command to continue. Confirm the original update affects zero rows. If provider behavior, transaction locks, or callback ordering prevents this deterministic interleaving, stop and redesign the test; do not weaken the assertion or use sleeps. For #43, additionally use `DbTransactionInterceptor.TransactionRollingBackAsync` (which EF Core invokes just before provider `RollbackAsync`) to cancel the HTTP request CTS at that precise boundary; record both tokens and assert the HTTP token is cancelled while the bounded rollback token delivered to the interceptor/provider remains uncancelled. For #44, a test-only `TransactionRollingBackAsync` interceptor throws before the provider rollback call; assert disposal and fresh-context reconciliation. This is an interceptor-injected pre-provider failure only, not proof of a real network partition, provider rollback failure, or SQL Server outage. For #45, reuse the existing `PostCommitExceptionInterceptor.TransactionCommittedAsync` to simulate the application observing an exception after the provider has committed. Do not add a new production transaction-fault interface solely for tests. |
| **Expected Files** | `tests/RetailFlow.Api.IntegrationTests/CheckoutLeaseAndCookieScopeTests.cs`, `tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs`, shared disposable SQL fixture from WP-00 if needed. |
| **Database Impact** | Isolated disposable SQL Server test databases only. |
| **Dependencies** | `WP-00` and WP-05; all #36–#48 pass before Gate C3/M3 preparation. |
| **Risk** | **High**. |
| **Tests** | Section 7.3 #36–#48: 10 SQL-backed integration/concurrency scenarios (#36–#42 and #46–#48) plus 3 deterministic interceptor-fault/cancellation scenarios (#43–#45). |
| **Acceptance Criteria** | 13/13 scenarios pass with fresh-context assertions; no `Thread.Sleep`; #43 verifies the independent rollback token is not cancelled after the request token is cancelled; #44 accurately reports interceptor-injected failure; #45 confirms read-after-commit reconciliation and no duplicate writes. |
| **Rollback** | Test-only changes can be reverted independently; no production fault-injection seam is introduced. |
| **Owner Approval** | **Required** (`Gate D`). |
| **Evidence Gaps** | Runtime results; interceptor behavior and SQL provider behavior must be confirmed in the test environment. |

#### WP-05M — M3 Migration Preparation (After WP-05/WP-06B)

| Field | Content |
|---|---|
| **Objective** | Add `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` with `Restrict` after the application write order has been corrected and proven. |
| **Actual Evidence** | `CheckoutRequestConfiguration.cs` currently has no composite Order FK; `OrderConfiguration.cs` already defines `AK_Orders_StoreId_Id`; `OrderId` is nullable for non-completed requests. |
| **Proposed Changes** | Configure the composite FK to the existing alternate key; generate M3 only after M1/M2 are already represented in the same model snapshot; inspect generated C#/SQL; test upgrade, valid completed checkout, nullable OrderId states, pre-existing orphan/cross-store rows, trusted FK state, runtime enforcement, and Down/re-upgrade on isolated databases. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs`, M3 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, migration tests. |
| **Database Impact** | One composite FK (`NO_ACTION`) on `(StoreId, OrderId)`. When `OrderId` is `NULL`, the optional relationship remains valid for `InProgress`/`Failed` records; when non-null, both StoreId and OrderId must match an Order. |
| **Dependencies** | `WP-00`, WP-04/M1, WP-03/M2, WP-05, WP-06B, `Gate C3`. Target deployment separately requires `Gate E`. |
| **Risk** | **High** — M3 must fail safely on existing orphan/mismatched OrderIds; old CheckoutService binaries must not continue finalizing requests after deployment of M3. |
| **Tests** | Section 7.4 M3 #64–#71 (8 scenarios), plus the full M1→M2→M3 chain scenario #72. |
| **Acceptance Criteria** | All eight M3 scenarios and chain test pass; FK is enabled/trusted; failed DDL leaves no partial FK or migration-history advance; generated SQL reviewed; old binary/background workers are drained before target application; Down-before-binary-revert sequence proven on disposable DB. |
| **Rollback** | Drain the WP-05-compatible application and workers; apply M3 `Down()` only under approved rollback plan; then revert application binary. If `Down()` is unsafe, use a verified restore procedure. Never run old CheckoutService while M3 FK is active. |
| **Owner Approval** | **Required** (`Gate C3` authorizes migration creation/disposable validation; `Gate E` independently authorizes named target deployment). |
| **Evidence Gaps** | Target `CheckoutRequests` population is unknown until exact target precheck is run; local audit database had zero CheckoutRequests. |

#### WP-07 & WP-08 — Deferred / Optional

- **WP-07 — Optional indexes:** `IX_CheckoutRequests_StoreId_OrderId` and `IX_AspNetUsers_StoreId` remain deferred pending actual query/workload/Query Store evidence. Do not add indexes based only on FK existence.
- **WP-08 — Optional alternate-key cleanup:** `AK_OrderItems_StoreId_Id` removal remains deferred. Confirm all code, database constraints, external integrations, migration compatibility, and rollback path before any removal.

---

### 5. Dependency Graph and Execution Sequence

```mermaid
flowchart TD
  GateT0["Gate T0: Test DB Isolation Approval"] --> WP00["WP-00: Disposable SQL Test Harness"]
  WP00 --> AllTests["All Phase 7 SQL Tests Allowed"]

  GateA1["Gate A1: Identity Scope Direction"] --> GateB["Gate B: Identity Code Approval"]
  GateA2["Gate A2: Claims / Roles / TOCTOU Decisions"] --> GateB
  GateB --> WP01["WP-01: Scoped Ticket Issue + Renewal"]
  WP01 --> WP02["WP-02: Claims / Role Store / SecurityStamp"]
  WP02 --> GateC2["Gate C2: M2 Creation & Disposable Test Approval"]

  GateA3["Gate A3: Cart/Product FK Direction"] --> GateC1["Gate C1: M1 Creation & Disposable Test Approval"]
  GateC1 --> WP04["WP-04: M1 Creation & Disposable Validation"]
  WP04 --> WP03["WP-03: M2 Creation & Disposable Validation"]
  GateC2 --> WP03

  WP06A["WP-06A: Read-only Checkout Audit (Done)"] --> GateA4["Gate A4: Checkout Architecture Approval"]
  GateA4 --> GateD["Gate D: Checkout Code/Test Approval"]
  GateD --> WP05["WP-05: Checkout Reorder & Rollback Safety"]
  WP05 --> WP06B["WP-06B: 13 Checkout Acceptance Scenarios"]

  WP03 --> GateC3["Gate C3: M3 Creation & Disposable Test Approval"]
  WP06B --> GateC3
  GateC3 --> WP05M["WP-05M: M3 Creation & Disposable Validation"]

  WP04 --> PreM1["M1 Target Precheck + Compatibility"]
  WP03 --> PreM2["M2 Target Precheck + Identity Rollout/Drain"]
  WP05M --> PreM3["M3 Target Precheck + WP-05 Rollout/Drain"]
  PreM1 --> GateE1["Gate E: Explicit Target Approval for M1"]
  PreM2 --> GateE2["Gate E: Explicit Target Approval for M2"]
  PreM3 --> GateE3["Gate E: Explicit Target Approval for M3"]
```

**Migration serialization rule:** regardless of parallel code-review activities, EF migration scaffolding must be serialized on the integrated branch: `M1` first, then `M2`, then `M3`, each against the prior migration's resulting model snapshot. M2 requires the Identity code rollout compatible with its constraints; M3 requires the WP-05 checkout binary and draining of incompatible old instances/workers.

**Gate E placement:** Gate E occurs **before** any target-environment migration action. Prechecks, compatibility analysis, backup/restore verification, drain/maintenance planning, and exact binary/migration identification are prepared first; owner approves Gate E; only then may the named target be changed. Gate E does not authorize or precede migration scaffolding/disposable testing.

---

### 6. Pre-Migration Diagnostics and Environment Safeguards

#### 6.1 SQL test database safeguards (WP-00)

- Both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE` must be explicitly supplied; missing values fail fast. Parse the connection with `SqlConnectionStringBuilder`, require `InitialCatalog = master`, and compare `DataSource` to the configured expected value using a documented normalization rule.
- Do not fall back to `RETAILFLOW_CONNECTION`, `ConnectionStrings__RetailFlow`, or a hard-coded `RetailFlowProduct` database.
- Create a unique DB name owned by the fixture/run, use it for all `DbContext` and `WebApplicationFactory` connections in that fixture, and drop only that DB during fixture disposal.
- CI may use the existing ephemeral SQL Server container, but its test database must be separate from the Product migration smoke-test database.
- Migration upgrade/failure/Down/re-upgrade tests must each use independently disposable DB state; never share partially migrated state across test scenarios.
- Verify database identity with `SELECT DB_NAME()` and verify the connected `DataSource` matches the expected server. Log only the database name and non-secret server identifier, never credentials or a connection string.

#### 6.2 Target-only `SELECT` prechecks

Run these read-only checks against the **exact named target database** before the matching Gate E. They are not executed automatically by EF `Migration.Up()` unless a deployment guard is separately implemented. A non-zero result blocks Gate E until the owner approves remediation. SQL Server constraint creation with validation must independently reject invalid existing rows; the tests must verify that DDL failure does not leave an untrusted/disabled partial FK or incorrectly advance migration history.

- **M1 — CartItems to Products:**

```sql
SELECT COUNT(*) AS OrphanOrCrossStoreCartItems
FROM CartItems AS ci
WHERE NOT EXISTS (
    SELECT 1 FROM Products AS p
    WHERE p.StoreId = ci.StoreId AND p.Id = ci.ProductId
);
```

- **M2 — SessionTickets and Users:**

```sql
SELECT COUNT(*) AS OrphanSessionUserIds
FROM SessionTickets AS st
WHERE NOT EXISTS (SELECT 1 FROM AspNetUsers AS u WHERE u.Id = st.UserId);

SELECT COUNT(*) AS InvalidSessionStoreIds
FROM SessionTickets AS st
WHERE st.StoreId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM Stores AS s WHERE s.Id = st.StoreId);

SELECT COUNT(*) AS InvalidUserStoreIds
FROM AspNetUsers AS u
WHERE u.StoreId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM Stores AS s WHERE s.Id = u.StoreId);
```

The last query intentionally excludes valid `NULL` StoreId PlatformAdmin users.

- **M3 — CheckoutRequests to Orders:**

```sql
SELECT COUNT(*) AS OrphanOrCrossStoreCheckoutOrderIds
FROM CheckoutRequests AS cr
WHERE cr.OrderId IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM Orders AS o
      WHERE o.StoreId = cr.StoreId AND o.Id = cr.OrderId
  );
```

The query intentionally excludes valid `NULL` OrderId rows. Before M3 target deployment, WP-05-compatible binaries/workers must be active and incompatible old CheckoutService instances drained.

#### 6.3 Target deployment evidence

For every Gate E request, attach:

1. Exact target environment/database and migration IDs (not aliases alone).
2. Exact application commit/image/version and compatibility matrix.
3. Precheck SQL output captured at the deployment window, with row counts and remediation evidence.
4. Verified backup/restore or point-in-time recovery evidence appropriate to the target.
5. Drain/maintenance plan, worker inventory, deployment order, and expected lock/downtime impact.
6. Post-deployment checks for `sys.foreign_keys.is_disabled = 0`, `is_not_trusted = 0`, expected FK definitions/actions, migration history, and application smoke tests.
7. Rollback decision tree, including when `Down()` is safe and when restore is required.

---

### 7. Planned Functional, Security, Concurrency, and Migration Acceptance Matrix (72 Scenarios)

**Execution prerequisites:** WP-00 must pass first. All DB-dependent tests use real SQL Server on disposable databases; no EF InMemory. Assertions must inspect final persisted state with a fresh `DbContext`. No `Thread.Sleep`; use deterministic barriers, controllable `TimeProvider`, and test-only EF interceptors. Existing tests must be mapped before new methods are added to avoid duplication.

#### 7.1 Identity, Claims, Roles, and Session Lifecycle — 33 scenarios

1. `StoreAsync_MissingNameIdentifier_RejectsTicket` — 0 `SessionTickets`.
2. `StoreAsync_DuplicateNameIdentifier_RejectsTicket` — 0 tickets.
3. `StoreAsync_MalformedNameIdentifier_RejectsTicket` — 0 tickets.
4. `StoreAsync_GuidEmptyNameIdentifier_RejectsTicket` — 0 tickets.
5. `StoreAsync_TenantUserMissingStoreIdClaim_RejectsTicket` — 0 tickets.
6. `StoreAsync_DuplicateStoreIdClaim_RejectsTicket` — 0 tickets.
7. `StoreAsync_MalformedStoreIdClaim_RejectsTicket` — 0 tickets.
8. `StoreAsync_GuidEmptyStoreIdClaim_RejectsTicket` — 0 tickets.
9. `StoreAsync_PlatformAdminWithStoreIdClaim_RejectsTicket` — 0 tickets.
10. `StoreAsync_TenantUserCrossStoreMismatch_RejectsTicket` — 0 tickets.
11. `StoreAsync_ValidSecurityStamp_PersistsSessionTicket` — ticket persisted.
12. `StoreAsync_MissingSecurityStampClaim_RejectsTicket` — 0 tickets.
13. `StoreAsync_DuplicateSecurityStampClaims_RejectsTicket` — 0 tickets.
14. `StoreAsync_StaleSecurityStamp_RejectsTicket` — 0 tickets.
15. `StoreAsync_ZeroDatabaseRoles_RejectsTicket` — 0 tickets.
16. `StoreAsync_MultipleDatabaseRoles_RejectsTicket` — 0 tickets.
17. `StoreAsync_UnsupportedDatabaseRole_RejectsTicket` — 0 tickets.
18. `StoreAsync_PrincipalRoleDoesNotMatchDatabaseRole_RejectsTicket` — 0 tickets.
19. `StoreAndRenewAsync_MissingOrDuplicateRoleClaims_FailClosed` — lifetime resolution fails closed and renewal does not extend an invalid ticket.
20. `UserClaims_RoleClaimTypeMutation_IsRejected` — Add/Replace/Remove reject reserved role claim type through every implemented `IUserClaimStore` mutation path.
21. `RoleClaims_RoleClaimTypeMutation_IsRejected` — DI resolves `ScopedRoleStore`; `RoleManager` Add/Remove claim paths reject reserved claim type.
22. `StoreAsync_PreExistingRoleClaimTypeCollisionInDb_RejectsTicket` — seeded DB collision rejected.
23. `StoreAndRenewAsync_InactiveDeletedOrMovedUser_RejectOrDoNotExtendTicket` — Store rejects; Renew does not extend persisted ticket.
24. `StoreAsync_ChildScopeStartsNull_SetsScopeBeforeUserManager` — child scope starts empty and becomes explicitly scoped before Identity lookup.
25. `CustomerRegistration_AutoSignIn_PersistsStoreTicket` — fresh-context assertion.
26. `MerchantOwner_SignIn_PersistsStoreTicket` — fresh-context assertion.
27. `PlatformAdmin_MfaVerifiedLogin_PersistsPlatformTicket` — StoreId null and `amr=mfa`.
28. `PlatformAdminEnrollment_RestrictedSession_RemainsSupported` — StoreId null; no `amr=mfa` before verification.
29. `MfaLogin_WithAmrMfa_PersistsTicket` — MFA-verified ticket.
30. `EnableTwoFactor_ReissuesMfaVerifiedSession` — fresh context verifies new MFA ticket and revocation.
31. `ConfirmTwoFactorReplacement_RevokesSessionsAndSignsOut` — zero tickets remain.
32. `DisableTwoFactor_RevokesSessionsAndSignsOut` — zero tickets remain.
33. `RegenerateRecoveryCodes_ReissuesSessionAndPreservesMfaState` — new ticket preserves `amr=mfa`.

#### 7.2 Cart Archive and Referential Integrity — 2 scenarios

34. `ArchiveProduct_PreservesCartItems_MarksUnavailableInCart_AndRejectsAtCheckout` — CartItem remains; cart DTO marks unavailable; Checkout rejects.
35. `CartItem_CrossStoreOrMissingProduct_IsRejectedByCompositeForeignKey` — SQL Server FK error 547.

#### 7.3 Checkout and Concurrency — 13 scenarios

36. `Checkout_ActiveLease_CannotBeStolen` — Worker A lease remains untouched.
37. `Checkout_ExpiredLease_CanBeTakenOver` — exactly one recovery; new ClaimToken.
38. `Checkout_ConcurrentTakeover_HasSingleWinner` — one recovery winner; other caller is `ConcurrentInFlight`.
39. `Checkout_StaleWorkerA_CannotComplete` — fenced update affects zero rows; Worker A writes roll back.
40. `Checkout_StaleWorkerA_CannotFailWorkerBClaim` — failure marker affects zero rows.
41. `Checkout_WorkerB_CompletesSuccessfully` — one Order; request Completed.
42. `Checkout_LeaseGenerationChangedAfterFirstSaveChanges_RollsBackAllWrites` — a test-only command interceptor catches the exact fenced `CheckoutRequests` UPDATE after first SaveChanges, then uses an independent context/connection to atomically change the claim token/lease generation with a compare-and-set predicate (`Id` + old `ClaimToken` + `InProgress`); assert one competing row update, allow the original SQL to continue and assert it affects zero rows. A fresh context must see no Order/OrderItems from Worker A, inventory restored, CartItems intact, and the competing generation preserved. This is a deterministic test interleaving, not a second real checkout worker.
43. `Checkout_RequestCancelledDuringRollback_BoundedTokenStillRollsBack` — reuse the post-SaveChanges claim-generation interleaving from #42; at `TransactionRollingBackAsync`, cancel the HTTP CTS immediately before provider rollback, record that the HTTP token is cancelled while the independent bounded rollback token received by EF/provider remains uncancelled, then verify persisted state and reconciliation using a fresh context.
44. `Checkout_RollbackInterceptorFailure_DisposesAndReconciles` — test-only interceptor throws before provider rollback; asserts disposal/uncertain-outcome handling and fresh-context reconciliation. This is explicitly an interceptor-injected failure, not proof of a real network partition or SQL Server outage.
45. `Checkout_UnknownCommitOutcome_ReconcilesWithoutDuplicates` — existing `PostCommitExceptionInterceptor.TransactionCommittedAsync` simulates the app receiving an exception after the provider has committed; reconciliation returns Replayed and no duplicate Order/reservation is created.
46. `Checkout_FreshDbContext_VerifiesNoDuplicateOrders` — one Order across competing workers.
47. `Checkout_FreshDbContext_VerifiesNoDuplicateInventoryReservations` — reservation incremented once.
48. `Checkout_FreshDbContext_VerifiesNoStaleCartItemDeletion` — stale worker does not delete CartItems.

#### 7.4 Per-Migration and Chain Verification — 24 scenarios

**DDL failure vs target precheck distinction:** the SELECT checks in Section 6 are pre-deployment diagnostics and do not automatically stop EF `Up()`. The tests below separately prove that SQL Server rejects a migration's validated FK DDL when invalid existing data is present (expected SQL error 547), and that the failed migration leaves no partially enabled/untrusted FK or incorrectly advanced migration history. Runtime FK tests prove rejection of invalid new writes after a successful migration.

##### M1 — Cart/Product FK (6 scenarios)

49. `Migration_M1_UpgradeFromPreviousMigration_Succeeds`
50. `Migration_M1_WithValidRepresentativeCartItemsAndProducts_Succeeds`
51. `Migration_M1_AddConstraint_WithExistingOrphanCartItems_FailsWithSql547`
52. `Migration_M1_CrossStoreAndMissingProduct_EnforcedByForeignKey`
53. `Migration_M1_ForeignKey_IsEnabledAndTrusted`
54. `Migration_M1_DownAndReUpgrade_Succeeds`

##### M2 — Identity/Session FKs (9 scenarios)

55. `Migration_M2_UpgradeFromPreviousMigration_Succeeds`
56. `Migration_M2_WithPlatformAdminNullableStoreId_Succeeds`
57. `Migration_M2_WithStoreScopedUsersAndSessionTickets_Succeeds`
58. `Migration_M2_AddConstraint_WithOrphanSessionTicketUserId_FailsWithSql547`
59. `Migration_M2_AddConstraint_WithInvalidAspNetUsersStoreId_FailsWithSql547`
60. `Migration_M2_AddConstraint_WithInvalidSessionTicketStoreId_FailsWithSql547`
61. `Migration_M2_UserHardDelete_CascadesToSessionTickets`
62. `Migration_M2_AllThreeForeignKeys_AreEnabledAndTrusted`
63. `Migration_M2_DownAndReUpgrade_Succeeds`

##### M3 — CheckoutRequest/Order FK (8 scenarios)

64. `Migration_M3_UpgradeFromPreviousMigration_Succeeds`
65. `Migration_M3_WithCompletedCheckoutAndSameStoreOrder_Succeeds`
66. `Migration_M3_WithNullOrderIdForInProgressOrFailedCheckout_Succeeds`
67. `Migration_M3_AddConstraint_WithExistingOrphanOrderId_FailsWithSql547`
68. `Migration_M3_AddConstraint_WithCrossStoreOrderIdMismatch_FailsWithSql547`
69. `Migration_M3_ForeignKey_IsEnabledAndTrusted`
70. `Migration_M3_DownAndReUpgrade_Succeeds`
71. `Migration_M3_RuntimeCrossStoreOrderReference_IsRejectedByForeignKey`

##### Combined chain (1 scenario)

72. `Migration_M1_M2_M3_EndToEndChainSmokeTest_Succeeds`

---

### 8. Observability and Safe Audit Events

- **Identity:** session issue/renew/revoke success and failure; rejection reason category; scope type; MFA session re-issuance. Never log raw claims, cookies, tickets, stamps, passwords, MFA secrets, or recovery codes.
- **Checkout:** lease acquisition/takeover, fencing rejection, transaction begin/commit/rollback attempt/result, rollback timeout/failure, commit uncertainty, reconciliation outcome. Include safe correlation/trace IDs and operation identifiers where available.
- **Forbidden:** raw `SessionTicket`, cookie value, `SecurityStamp`, passwords, TOTP/Authenticator secrets, recovery codes, access tokens, or unnecessary PII. Do not add sensitive values to exception messages.
- **Verification:** test/audit assertions must confirm event category and absence of prohibited sensitive values when logging behavior is changed.

---

### 9. Independent Approval Gates

| Gate | Approval scope | What it authorizes | What it does **not** authorize |
|---|---|---|---|
| **Gate T0** | Disposable SQL test isolation | Changes to test fixture/CI configuration required by WP-00 | Production code, production DB, or target deployment changes |
| **Gate A1** | Identity scope architecture | Direction 2 and scoped child-scope validation design | Identity implementation |
| **Gate A2** | Claims/roles/TOCTOU architecture | Reserved role claim type, strict role parity, A2-D1/D2 owner decisions | Identity implementation or any unapproved role schema migration |
| **Gate A3** | Cart/Product FK | Composite FK and index design for M1 | Migration creation or target deployment |
| **Gate A4** | Checkout transaction/fencing | WP-05 transaction order, bounded rollback, reconciliation strategy | Checkout implementation |
| **Gate B** | Identity implementation | WP-01/WP-02 production code and test changes | Schema migration or target deployment |
| **Gate C1** | M1 migration preparation | Create/review/test M1 on disposable SQL Server | Apply M1 to any persistent target |
| **Gate C2** | M2 migration preparation | Create/review/test M2 on disposable SQL Server after M1 in chain | Apply M2 to any persistent target |
| **Gate C3** | M3 migration preparation | Create/review/test M3 on disposable SQL Server after WP-05/WP-06B | Apply M3 to any persistent target |
| **Gate D** | Checkout implementation/testing | WP-05/WP-06B production/test changes | M3 migration creation or target deployment |
| **Gate E** | Target deployment | Apply explicitly named migration(s) to explicitly named target with approved binary/backup/drain/precheck/rollback plan | Any other environment, migration, binary, or deployment window |

Gate E is per target deployment request, not a blanket approval. It must be approved **after** disposable validation and target precheck/compatibility evidence, but **before** executing any target mutation. The migration-creation gates C1–C3 are independent and occur before Gate E.

---

### 10. Risk Register, Rollback, and Open Decisions

| ID | Severity | Risk / evidence | Required treatment |
|---|---|---|---|
| R-00 | **Critical** | Test fixture can fall back to persistent `RetailFlowProduct` and run migrations locally. | WP-00 / Gate T0 before local Phase 7 SQL tests. |
| R-01 | **Critical** | Checkout currently writes `CheckoutRequest.OrderId` before Order persistence and uses request cancellation token for rollback. | WP-05 / Gate A4 + Gate D; TDD and deterministic failure tests. |
| R-02 | **High** | Singleton ticket store does not establish scoped Identity context or revalidate user/security stamp before storing. | WP-01 / Gate A1 + Gate B. |
| R-03 | **High** | Principal/persisted role cardinality and role-claim collision are not fail-closed; no custom role store registration. | WP-02 / Gate A2 + Gate B; settle A2-D1 and A2-D2. |
| R-04 | **Medium** | Session/user StoreId relationships are not physically enforced; ticket StoreId equality with user StoreId remains an application invariant across separate FKs. | WP-03 / Gate C2; WP-01 runtime validation. |
| R-05 | **Medium** | CartItems can carry orphan/cross-store Product references outside CartService. | WP-04 / Gate C1. |
| R-06 | **High** | Existing target rows may violate proposed constraints; local dev DB has no representative rows. | Exact target prechecks and Gate E. |
| R-07 | **Medium** | `StoreAsync` validation and ticket persistence have a TOCTOU window against concurrent membership/security-stamp changes. | Explicit A2-D2 owner decision; do not imply atomicity. |

#### Rollback principles

- Revert binaries and schema in a compatibility-safe order; do not mechanically run `Down()` before checking whether the currently deployed binary still depends on the new FK.
- For M3, old CheckoutService instances/workers must be drained before the FK is active; rollback requires draining the WP-05 binary, applying M3 `Down()`, then reverting the binary.
- For every migration, prove `Down()` and re-upgrade on disposable SQL Server before Gate E. If target `Down()` is not safe after real writes, use a separately verified restore/repair plan.
- Capture target backups/restore evidence before Gate E. A backup's existence is not proof of recoverability; restore validation is required by the deployment owner.

#### Owner decisions still required

1. Gate T0 — authorize implementation of the disposable SQL test harness.
2. Gate A1 — approve scoped Identity context inside the ticket-store child scope.
3. Gate A2-D1 — DB-level single-role uniqueness vs application enforcement + fail-closed detection.
4. Gate A2-D2 — accept documented TOCTOU residual vs commission a separate stronger serialization design.
5. Gate A2 — approve reserved role-claim type and custom role-store guard.
6. Gate A3 — approve CartItems/Product composite FK.
7. Gate A4 — approve Checkout transaction/rollback sequence.
8. Gates B/C1/C2/C3/D — approve each implementation or migration-preparation scope when its dependencies are met.
9. Gate E — approve each exact target deployment separately; no target is currently approved.

---

### 11. Official References (Version-Aware)

The recommendations below are based on the .NET 10 / EF Core 10 APIs used in the project. Official references are normative for API/provider behavior; they do not replace source-code and SQL Server integration testing.

1. **EF Core — Foreign and Principal Keys / Alternate Keys / Composite FKs**: <https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys>
   - Supports using primary or alternate principal keys; composite principal/FK property order must match.
2. **EF Core — ExecuteUpdate and ExecuteDelete**: <https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete>
   - Operations execute immediately, bypass the ChangeTracker, and require explicit transaction boundaries when combined with other writes; rows-affected can implement application concurrency fencing.
3. **EF Core — Transactions**: <https://learn.microsoft.com/en-us/ef/core/saving/transactions>
   - Explicit transaction support; manually controlled transactions are incompatible with implicitly invoked retrying execution strategies unless the complete transaction is executed through the strategy; SaveChanges uses transactions by default.
4. **EF Core — Interceptors**: <https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors>
   - `IDbCommandInterceptor` and `IDbTransactionInterceptor` intercept command execution and transaction events; `AddInterceptors` can be applied to a specifically constructed `DbContextOptions` instance, allowing test-only injection without changing Production DI.
5. **EF Core 10 — `DbTransactionInterceptor` API**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.entityframeworkcore.diagnostics.dbtransactioninterceptor?view=efcore-10.0>
   - Includes `TransactionRollingBackAsync` before provider rollback and `TransactionRolledBackAsync` after rollback.
6. **ASP.NET Core Identity 10 — `IdentityBuilder.AddRoleStore<TStore>`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.identitybuilder.addrolestore?view=aspnetcore-10.0>
   - Registers an `IRoleStore<TRole>` implementation; runtime DI resolution remains a required test.
7. **ASP.NET Core Identity 10 — `RoleManager.AddClaimAsync`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.rolemanager-1.addclaimasync?view=aspnetcore-10.0>
   - The API used for role claim mutation; the custom role store must be reached through the actual DI registration.
8. **ASP.NET Core Identity EF Core 10 — `RoleStore<TRole,TContext,TKey>`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.entityframeworkcore.rolestore-3?view=aspnetcore-10.0>
   - Confirms the three-generic-parameter EF RoleStore type used by the proposed subclass and exposes role-claim store operations. Exact virtual override signatures/constraints must still compile against the repository's restored package versions.
9. **ASP.NET Core Identity 10 — Identity configuration and Security Stamp validation**: <https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0>
   - Describes security-stamp validation, principal refresh, and the trade-off of validation intervals.
10. **ASP.NET Core Identity 10 — `SecurityStampValidatorOptions.ValidationInterval`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.securitystampvalidatoroptions.validationinterval?view=aspnetcore-10.0>
   - Documents the validation interval option; implementation-specific boundary behavior and current cookie-event branches must still be checked against source.
11. **SQL Server — Disable/Trust Foreign Key Constraints**: <https://learn.microsoft.com/en-us/sql/relational-databases/tables/disable-foreign-key-constraints-with-insert-and-update-statements>
    - Distinguishes enabled constraints from trusted constraints; `WITH CHECK CHECK CONSTRAINT` validates existing data and restores trust.
12. **SQL Server — Create Foreign Key Relationships**: <https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17>
    - SQL Server FK constraints may reference primary or unique keys and can be defined over composite columns.
13. **OWASP — Multi-Tenant Security Cheat Sheet**: <https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html>
    - Tenant context must be bound to server-verified identity/membership; client-provided tenant selectors are not authorization proof; tenant boundaries must be enforced across access paths.


14. **Microsoft.Data.SqlClient 6.1 — `SqlConnectionStringBuilder`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder?view=sqlclient-dotnet-core-6.1>
   - Exposes typed `InitialCatalog` and `DataSource` properties for inspecting the target catalog and SQL Server endpoint; WP-00 must use the builder rather than parse/concatenate connection-string text.
15. **SQL Server — `CREATE DATABASE`**: <https://learn.microsoft.com/en-us/sql/t-sql/statements/create-database-transact-sql?view=sql-server-ver17>
   - Database creation is a DDL operation that must run in autocommit mode; it is separate from the EF migration transaction.
16. **SQL Server — `DROP DATABASE`**: <https://learn.microsoft.com/en-us/sql/t-sql/statements/drop-database-transact-sql?view=sql-server-ver17>
   - A database cannot be dropped while in use; Microsoft documents switching to `SINGLE_USER` and executing the switch/drop in the same batch. `DROP DATABASE` must run in autocommit mode.

---

### 12. Readiness Decision

**Engineering plan review:** `READY FOR OWNER GATE DECISIONS`.

**Implementation state:** `NOT STARTED / NOT APPROVED` by this document. The first executable package is WP-00 and requires Gate T0. After WP-00 passes, proceed one package at a time under its own architecture/implementation/migration gate. No target database deployment is approved.

**Phase 7.1 exit criteria:**

- Owner decisions A1, A2-D1, A2-D2, A3, and A4 are recorded.
- WP-00 is approved and its local/CI test-isolation design is implemented and independently verified before Phase 7 SQL tests run.
- The local coding agent confirms the worktree baseline and all actual file paths/DI/package signatures before RED.
- Every implementation package follows the RetailFlow Engineering Methodology v1.1: source investigation, official version-matched research, PoC/RED, implementation, same-test GREEN, regression/security/concurrency checks, independent review, and evidence-based closure.
- Every migration is serially scaffolded, reviewed, and tested on isolated SQL Server before any separate Gate E target request.

`END OF PHASE 7.1 IMPLEMENTATION READINESS PLAN`

---

# PART IV — WP-00 SQL Integration Test Isolation (Gate T0 only)

> **Consolidated from:** `Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2(2).md`.
> **Note:** This is the reviewed v2 prompt, including disposable SQL Server host isolation and SqlClient connection-string hardening. It supersedes the older WP-00 prompt.

## WP-00 — SQL Integration Test Isolation
### Tier 3 Implementation Specification (Gate T0 only)

**Project:** RetailFlow
**Repository:** `ayhm325/RetailFlow`
**Local worktree:** `C:\Users\ayhm3\source\RetailFlow`
**Reviewed remote baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
**Framework:** .NET 10 / EF Core 10.0.15 / SQL Server
**Authorized scope:** WP-00 test infrastructure and CI test configuration only.
**Canonical engineering reference:** `Part III — Phase 7.1 Implementation Readiness & Execution Sequencing` in this consolidated pack, together with RetailFlow Engineering Methodology v1.1. A stale repository copy may still exist as `Phase-7.1-Implementation-Readiness(5).md`; it omits WP-00 and retains the earlier 14 Checkout / 23 Migration split. It is not authoritative. For WP-00, use the supplied reviewed revision as authoritative; do not silently take sequencing/counts from the older copy.

---

### 1. Objective and owner authorization

Implement WP-00 so Product Host SQL integration and migration tests can only run against explicitly provisioned, uniquely named, disposable SQL Server databases. Remove every silent fallback from Product Host test fixtures to `RetailFlowProduct` or to general runtime application connection settings.

The owner's instruction to begin implementation authorizes **Gate T0 / WP-00 only**. It does not authorize WP-01/WP-02 Identity production changes, Checkout production changes, EF model changes, migrations M1/M2/M3, persistent Product database changes, or any deployment.

### 2. Baseline and stop conditions

1. Inspect `git status --short --branch`, `git rev-parse HEAD`, and `git rev-parse origin/main` before editing. Do not reset, clean, stash, checkout over, or overwrite existing local modifications.
2. The reviewed remote baseline is `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`. Compare local source to this baseline and report differences that affect WP-00.
3. The owner's previously reported local documentation modifications are outside this task. Preserve them.
4. If `HEAD`, fixture implementation, connection resolver, test projects, CI workflow, or package versions differ materially, record exact paths/lines and stop only the affected portion until reconciled. Do not silently redesign the plan.
5. **Do not run the existing Product Host SQL integration test suite before the unsafe fallback has been removed.** Existing fixture initialization calls `Database.MigrateAsync()` and may target the persistent `RetailFlowProduct` database.
6. The repository's `Phase-7.1-Implementation-Readiness(5).md` copy is not the current execution plan. Preserve it and all other local documentation in this WP, but record the exact drift. Do not edit documentation in WP-00. Part III — Phase 7.1 in this consolidated pack is the controlling plan for this task.
7. **SQL host isolation is a hard precondition:** use a dedicated disposable SQL Server instance/container that does not host `RetailFlowProduct`, production data, or unrelated persistent databases. Do not use the existing `Ayhm`/developer SQL Server instance merely because a different database name can be generated. If a dedicated local SQL Server cannot be provisioned, stop the database-dependent portion as `Blocked`; do not fall back to the existing instance.

### 3. Proven source evidence / root cause

At the reviewed baseline, `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` contains `CatalogSqlTestFixture` with these properties:

- `ResolveConnectionString()` reads `RETAILFLOW_CONNECTION`, then `ConnectionStrings__RetailFlow`, then uses a hard-coded local default `Server=.;Database=RetailFlowProduct;...`.
- `InitializeAsync()` creates a `WebApplicationFactory` and calls `db.Database.MigrateAsync()`.
- `DisposeAsync()` disposes the host but does not drop a database owned by the fixture.
- `DeleteStoresAsync()` deletes rows associated with supplied Store IDs; it is not database isolation and cannot protect migration tests from modifying the shared schema.

At the same baseline, `.github/workflows/ci.yml` provisions an ephemeral SQL Server Docker container and removes it in an `if: always()` cleanup step. Preserve that CI container lifecycle. However, the CI Product migration smoke-test database (`RetailFlowProduct`) must remain separate from per-fixture xUnit databases.

Existing test code already uses `DbTransactionInterceptor` and per-context `DbContextOptionsBuilder.AddInterceptors` in `CheckoutIdempotencyExpirationTests.cs`. That is relevant to later WP-06B only; do not change it in WP-00.

### 4. Research and engineering decisions

Use the Microsoft documentation linked in the reviewed Phase 7.1 document and verify the installed package/API versions. The directly relevant references are:

- [SqlConnectionStringBuilder API](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder?view=sqlclient-dotnet-core-6.1) and [SqlClient connection options](https://learn.microsoft.com/en-us/sql/connect/ado-net/connection-options?view=sql-server-ver17) for typed `InitialCatalog`, `DataSource`, `AttachDBFilename`, `UserInstance`, and `FailoverPartner` properties/options.
- [SqlConnectionStringBuilder.AttachDBFilename](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder.attachdbfilename?view=sqlclient-dotnet-6.1): a supplied attach-file setting attaches the database and makes it the default database for the connection; reject it rather than trusting `InitialCatalog` alone.
- [SQL Server CREATE DATABASE](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-database-transact-sql?view=sql-server-ver17): creation must run in autocommit mode, not inside explicit or implicit transactions; the page documents creation permissions and recommends restricting them to a small set of logins.
- [SQL Server DROP DATABASE](https://learn.microsoft.com/en-us/sql/t-sql/statements/drop-database-transact-sql?view=sql-server-ver17): drop must run in autocommit mode; Microsoft documents `SINGLE_USER WITH ROLLBACK IMMEDIATE` and running the mode switch/drop in the same batch.
- EF Core interceptors and transaction docs are background references for later WP-06B, not a reason to add production abstractions here.

The implementation decision is:

1. Require both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE`.
2. Parse the supplied connection with `Microsoft.Data.SqlClient.SqlConnectionStringBuilder`.
3. Require `InitialCatalog == "master"` (case-insensitive). Reject any other initial catalog, including `RetailFlowProduct`.
4. Compare `DataSource` with the explicitly configured expected DataSource. Use a documented, conservative comparison (trim plus case-insensitive equality); do not attempt DNS/alias resolution or guess whether a server is “test”. Missing expected DataSource or mismatch must fail before opening a connection or creating a database.
5. Reject connection-string routing/attachment options that can undermine the `master`/DataSource guard: `AttachDBFilename` must be empty, `UserInstance` must be `false`, and `FailoverPartner` must be empty. Use `SqlConnectionStringBuilder` properties; do not parse raw connection-string substrings. Add tests proving each rejected option fails before SQL access. For the administrative `master` connection used by CREATE/DROP, set `Enlist = false` (or otherwise prove it cannot auto-enlist in an ambient `TransactionScope`) so the DDL runs in autocommit mode. Do not rely on a comment that says “no transaction”.
6. Create a unique database name per fixture/run, e.g. `RetailFlowTest_<Guid:N>`, and use a strict identifier allow-list such as `^RetailFlowTest_[0-9a-f]{32}$`. Identifiers cannot be SQL parameters; validate first and quote as a SQL identifier. Never concatenate a caller-provided database name.
7. Create the database from the validated `master` connection in autocommit mode. Mark it as owned by this fixture only after `CREATE DATABASE` succeeds. A collision/error must fail; never adopt an existing database because its name has the expected prefix. Use a test principal with only the permissions required for database creation and cleanup on this dedicated instance; do not grant `sysadmin`/`dbcreator` on any shared or persistent instance. The CI `sa` account (or a local container's equivalent administrative account) is acceptable only while the SQL Server container itself is ephemeral, dedicated to this test run, and destroyed after use.
8. Create the target connection string by changing only `InitialCatalog` on a copy of the validated builder after the disallowed routing/attachment properties have been rejected. Inject that target connection into all Product Host test `DbContext` instances, `WebApplicationFactory` configuration, hosted services, background workers, and helpers for the fixture.
9. On disposal, first dispose hosted services, `WebApplicationFactory`, and all test-owned contexts; clear only the relevant SQL connection pool for the exact target connection; then connect to `master` and drop only the exact database recorded as created by this fixture. Use one autocommit SQL batch for the `SINGLE_USER WITH ROLLBACK IMMEDIATE` and `DROP DATABASE` operations. Never drop a database based on prefix matching alone.
10. If initialization fails after database creation, run the same ownership-checked cleanup path in `finally` while preserving the original initialization exception and reporting any cleanup failure separately. If CREATE may have succeeded remotely but the client cannot prove success/ownership, do not guess or delete by prefix; report a possible orphan database for manual review.
11. Keep migration tests isolated from each other. Every scenario that requires a predecessor migration state must create its own database (or an independently owned database fixture that is never shared across concurrent scenarios), migrate it to the exact predecessor ID, perform the scenario, and dispose it. Never reuse a database left in a partially failed migration state.

### 5. Scope — allowed files and forbidden changes

#### Allowed scope

- `tests/RetailFlow.Api.IntegrationTests/**` — SQL fixture/database lifecycle, migration-test helper/fixtures, and focused harness tests.
- `.github/workflows/ci.yml` — supply the dedicated test `master` connection and expected DataSource to Product Host integration tests, while preserving the existing ephemeral SQL Server container and Product migration smoke test.
- A narrowly required test-only configuration/helper file under the integration test project if the local project structure makes that cleaner.

Perform a repository-wide search of Product Host test projects for connection fallbacks, `UseSqlServer`, `Database.Migrate/MigrateAsync`, `IMigrator`, `WebApplicationFactory`, and database create/drop helpers. Inventory all matches before deciding the exact changed files. Do not modify IdentitySpike or SessionTransportSpike test infrastructure unless a concrete Product Host test-isolation dependency is discovered; report separate Spike paths rather than expanding scope automatically.

#### Explicitly forbidden

- No changes under `src/**` or production runtime code.
- No `RetailFlowDbContext` model/configuration changes.
- No EF migration or model snapshot generation/editing.
- No schema/data changes in the developer `RetailFlowProduct` database or any persistent/non-test database.
- No test connection fallback to `RETAILFLOW_CONNECTION`, `ConnectionStrings__RetailFlow`, appsettings, or a hard-coded Product database.
- No alteration to the existing CI ephemeral SQL Server create/cleanup lifecycle except wiring the new test-only settings and separating the xUnit fixture DB from the Product migration smoke DB.
- No new packages unless an actual missing API is demonstrated and the package choice is separately justified.
- No commit, push, PR, merge, deployment, or target database mutation.

### 6. Required implementation sequence (TDD)

#### Step 1 — Inventory before touching code

Search and record:

- Every Product Host SQL integration test fixture and connection resolver.
- Every direct `UseSqlServer`, `Database.MigrateAsync`, `IMigrator`, `EnsureCreated`, raw `CREATE/DROP DATABASE`, `WebApplicationFactory`, and background service startup in Product Host tests.
- All configuration aliases used by `ConnectionStringResolver` and the Product Host test startup.
- The exact CI environment variables and order in which migration smoke and test jobs run.

Deliver a table: path, current connection source, database lifecycle, whether it can hit Product DB, intended new isolation behavior.

#### Step 2 — RED: configuration and ownership safeguards

Add focused tests that prove:

- Missing `RETAILFLOW_TEST_SQLSERVER_CONNECTION` fails fast without attempting SQL connection.
- Missing `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE` fails fast.
- A DataSource mismatch fails before any SQL command runs.
- Any supplied connection whose `InitialCatalog` is not `master` is rejected, including `RetailFlowProduct`.
- Non-empty `AttachDBFilename`, `UserInstance=true`, or non-empty `FailoverPartner` is rejected before SQL execution.
- The administrative connection cannot auto-enlist in an ambient transaction; CREATE/DROP execute in autocommit mode.
- Invalid/generated database identifiers are rejected before SQL execution.
- A fixture that did not successfully create a database cannot drop it; a name prefix alone never grants ownership.

Run only these non-database/configuration tests first. Confirm RED is caused by the missing isolation behavior, not a broken fixture or test setup. Record exact test names and output.

#### Step 3 — Implement disposable database ownership

Implement a small internal test-only helper responsible for:

- Validating the master connection and expected DataSource.
- Generating and validating a fixture-owned database name.
- Creating the DB from `master` using autocommit SQL.
- Returning the exact fixture target connection string.
- Tracking the created DB name as an ownership token/state only after successful creation.
- Disposing contexts/host, clearing the exact connection pool, and dropping only the owned DB.
- Cleaning up correctly when fixture initialization fails midway.

Avoid global mutable static connection strings. Ensure parallel fixture instances have unique DB names and independent ownership state.

#### Step 4 — Wire every Product Host fixture/host to the owned database

- Remove `DefaultLocalConnectionString` and all general-runtime fallback reads from `CatalogSqlTestFixture`.
- Update fixture initialization so it creates its database from `master`, then supplies the target database connection to both `RETAILFLOW_CONNECTION` and `ConnectionStrings:RetailFlow` in the `WebApplicationFactory` in-memory configuration (or the exact configuration keys the local connection resolver actually consumes).
- Ensure the fixture's own `CreateDbContext()` and all other helpers use the same target connection.
- Verify `WebApplicationFactory`-created hosted services, health checks, background maintenance services, and any DI-resolved DbContext use the fixture DB too.
- `SELECT DB_NAME()` must return the owned DB from both a direct fixture DbContext and a DbContext resolved through the test host.
- Keep disposal ordering safe: stop host/background services and dispose contexts before dropping the DB.

#### Step 5 — Isolate migration scenarios

For each existing migration-specific test:

- Determine the exact migration predecessor and exact purpose of the scenario.
- Ensure each independent success/failure/Down/re-upgrade case starts from an independently owned database at that predecessor state.
- Failed migration tests must verify actual SQL Server DDL behavior, migration history state, and absence of partial/untrusted constraints using a fresh connection/context.
- Do not let migration scenarios mutate the shared Product test DB or another scenario's DB.
- Do not scaffold M1/M2/M3 in WP-00; those remain separately gated future packages.

#### Step 6 — Wire CI safely

Preserve the existing ephemeral Docker SQL Server container. In its startup step, additionally export:

- `RETAILFLOW_TEST_SQLSERVER_CONNECTION=Server=localhost,1433;Database=master;...` using the same ephemeral SQL credentials and TLS settings as the current container connection.
- `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE=localhost,1433` (or the exact `DataSource` value returned by the builder for the chosen connection string).

Keep `RETAILFLOW_CONNECTION` / `ConnectionStrings__RetailFlow` for the explicit Product migration smoke-test database if the workflow still needs them. Product Host test fixtures must use only the dedicated WP-00 variables to create their own DBs and must override the runtime connection inside their own `WebApplicationFactory`. Keep the existing `if: always()` Docker cleanup.

Never echo unmasked credentials or connection strings into workflow logs. Mask any newly constructed secret connection string.

#### Step 7 — GREEN and regression

After implementation:

1. Re-run the focused WP-00 RED tests and prove the same tests are now GREEN.
2. Run harness checks for missing/mismatched settings, non-master catalogs, unique parallel fixture DBs, `SELECT DB_NAME()` through every path, ownership-only cleanup, and failed-initialization cleanup.
3. Run the Product Host API integration suite only after all fixtures are proven to use disposable databases.
4. Run migration test subsets only against their owned predecessor-state DBs.
5. Run `dotnet build RetailFlow.slnx --configuration Release` and the relevant `dotnet test` project/solution commands using the local/global SDK pinned by `global.json`.
6. Validate CI workflow syntax and run the GitHub Actions workflow after push/PR only if separately approved. Do not push as part of this task.
7. Check `git diff --check`, whitespace, status, and verify no files outside allowed scope changed.

Do not use `Thread.Sleep` to establish test ordering. Use deterministic synchronization. Do not claim all 72 Phase 7 acceptance scenarios have passed merely because WP-00 harness checks pass.

### 7. Acceptance criteria for WP-00

WP-00 is complete only when all of the following are evidenced:

- Both dedicated test environment settings are mandatory and validated before SQL access.
- Provisioning runs only against a dedicated disposable SQL Server instance/container, not the existing developer instance containing `RetailFlowProduct` or any production/shared instance.
- `DataSource` is checked against the exact configured allow-list value; `InitialCatalog` must be `master` for the provisioning connection.
- `AttachDBFilename` and `FailoverPartner` are empty, `UserInstance` is false, and the administrative connection does not auto-enlist in an ambient transaction.
- No Product Host SQL test can fall back to `RetailFlowProduct` or general application connection settings.
- Each fixture owns a unique disposable DB, and parallel fixtures do not share it.
- Every fixture/test-host/worker DbContext uses the fixture-owned database (`SELECT DB_NAME()` evidence).
- Cleanup drops only the exact database successfully created by that fixture, and does not drop unrelated databases.
- Partial initialization is cleaned up without adopting/deleting a database the fixture did not create.
- Migration scenarios use isolated databases at exact predecessor states.
- CI's ephemeral SQL Server lifecycle remains intact; Product migration smoke and xUnit fixture databases are distinct.
- Relevant build and test results are recorded against the local commit SHA.
- No Production source, EF model/configuration, migration, persistent DB, user data, or deployment was changed.

### 8. Required final report

Return an implementation closure report with:

1. Task Tier and exact scope.
2. Local branch, `HEAD`, remote baseline, and pre/post `git status`.
3. Source inventory and files changed.
4. Root cause and exact fix.
5. Microsoft documentation URLs consulted and which implementation choices they support.
6. RED test names/output and why the failure represented the intended missing behavior.
7. GREEN, regression, build, migration-isolation, and harness test commands plus exact pass/fail counts.
8. Evidence for `SELECT DB_NAME()` and DataSource checks.
9. Evidence of database creation and cleanup ownership without exposing credentials.
10. CI YAML changes and workflow validation status.
11. Explicit declaration that no Production source, EF migrations, persistent database, commit, push, PR, merge, or deployment was changed/performed.
12. Remaining risks, limitations, and any stop condition encountered.

**Do not mark WP-00 `Verified` if any harness check or disposable database lifecycle assertion remains unrun.** If local SQL Server permissions are unavailable, complete only safe non-DB preparation, report `Blocked` for the DB-dependent portion, and do not use `RetailFlowProduct` as a workaround.

---

# PART V — Single-File Handoff Instructions

## 5.1 What to give the Coding Agent

For the current task, give the Coding Agent **this single file only** as the consolidated project reference. Direct it to:

1. Read Part I for governance, source-of-truth rules, and authorization boundaries.
2. Read Part II only as historical/schema context; re-verify actual local files before relying on it.
3. Use Part III as the authoritative Phase 7.1 plan.
4. Execute Part IV only: `WP-00 / Gate T0`.
5. Return the complete evidence-based WP-00 closure report required by Part IV. Do not proceed to another work package.

The separate `RetailFlow Engineering Methodology v1.1.pdf` remains the governing project methodology. Its operational requirements are summarized in Part I. If the Coding Agent already has that PDF in its workspace, keep it available as a governing reference; do not substitute a different methodology version.

## 5.2 Exact current authorization

**Authorized now:**
- WP-00 test-only database lifecycle/isolation work.
- Focused test harness changes in `tests/RetailFlow.Api.IntegrationTests/**`.
- The narrowly scoped `.github/workflows/ci.yml` settings described by Part IV, while preserving the existing ephemeral SQL Server container lifecycle.

**Not authorized now:**
- Any modification under `src/**`.
- Identity, roles, session, claims, checkout, cart, or production application behavior changes.
- EF Core entity/configuration/model snapshot changes.
- Creating or applying M1, M2, or M3.
- Any schema/data mutation to `RetailFlowProduct`, another persistent database, or a production/shared SQL Server instance.
- Commit, push, PR, merge, deployment, or target-environment mutation.
- Starting WP-01, WP-02, WP-03, WP-04, WP-05, WP-06B, WP-05M, WP-07, or WP-08.

## 5.3 WP-00 safety stop

The database-dependent part of WP-00 must use a **dedicated disposable SQL Server instance/container** that does not host the developer `Ayhm` instance, `RetailFlowProduct`, production data, or unrelated persistent databases. A unique database name on the existing developer instance is not sufficient isolation.

If a dedicated disposable SQL Server cannot be provisioned, the database-dependent portion is `Blocked`. The agent may complete safe non-database preparation, but must not use `RetailFlowProduct` or any other persistent database as a workaround.

## 5.4 Completion rule

Do not mark WP-00 complete or Gate T0 closed based only on an implementation report, a successful build, or passing non-database tests. Independently inspect the actual diff, test output, CI changes, database host identity, database ownership, `SELECT DB_NAME()` evidence, migration fixture isolation, and cleanup evidence. If any required evidence is missing, status remains `Partially Verified` or `Blocked`.

**End of consolidated pack.**
