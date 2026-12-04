# مخططات المعمارية والتدفقات

المخططات التالية تصف المسارات الظاهرة في Product Host عند baseline الحالي (`2026-12-04`). تم استخدام C4 للمكونات الثابتة، وFlowcharts/Sequence/State diagrams للتدفقات والسلوك.

## System Context (C4 Level 1)

```mermaid
flowchart LR
  C["Customer / Browser Client"]
  M["Merchant Owner / Browser Client"]
  P["Platform Admin / Browser Client"]
  RF["RetailFlow Product Host (ASP.NET Core Minimal API)"]
  DB[("SQL Server (RetailFlowDbContext)")]
  RD[("Redis (Distributed Rate Limiter)")]
  HIBP["HIBP Pwned Passwords API (k-Anonymity)"]
  SMTP["Email Delivery (IRetailFlowEmailSender / SMTP)"]
  C -->|"HTTP + Cookie"| RF
  M -->|"HTTP + Cookie"| RF
  P -->|"HTTP + Cookie"| RF
  RF -->|"EF Core"| DB
  RF -->|"Lua Sliding Window"| RD
  RF -->|"HTTPS Range Prefix (5 chars)"| HIBP
  RF -->|"Async Outbox Worker"| SMTP
```

لا يُرسم Frontend مستقل لأن شجرة هذا commit لا تحتوي تطبيق Client منفصل.

## Container / Layered Architecture (C4 Level 2)

```mermaid
flowchart TB
  subgraph Host["RetailFlow Product Host (.NET 10)"]
    API["RetailFlow.Api (HTTP Endpoints, Middleware, HealthChecks, Workers)"]
    APP["RetailFlow.Application (Contracts, DTOs, Service Interfaces)"]
    DOM["RetailFlow.Domain (Entities, Enums, Invariants)"]
    INF["RetailFlow.Infrastructure (EF Core, Identity, Redis, EmailOutbox, DI)"]
  end
  SQL[("SQL Server 2022")]
  REDIS[("Redis")]
  API --> APP
  API --> INF
  APP --> DOM
  INF --> APP
  INF --> DOM
  INF --> SQL
  INF --> REDIS
```

## Request & Tenant Resolution Pipeline

```mermaid
flowchart TD
  REQ["Incoming HTTP Request"] --> FH["ForwardedHeaders"]
  FH --> EX["ExceptionHandler & CorrelationIdMiddleware"]
  EX --> SC["StatusCodePages & 1 MiB Body Limit"]
  SC --> TLS["HSTS (Non-Dev) & HTTPS Redirection"]
  TLS --> HDR["Security Response Headers (CSP, COOP, CORP)"]
  HDR --> RT["UseRouting & SensitiveNoStore"]
  RT --> RL["UseRateLimiter (IP / Path Partition)"]
  RL --> SCOPE["RetailFlowIdentityScopeMiddleware"]
  SCOPE --> AUTH["UseAuthentication (Cookie + SqlSessionTicketStore)"]
  AUTH --> CSRF["CSRF Check (X-CSRF: 1 + Origin for Unsafe Methods)"]
  CSRF --> AUTHZ["UseAuthorization (Customer / MerchantOwner / PlatformAdmin)"]
  AUTHZ --> FILTER["Endpoint Filters (StoreResolution + TenantClaimMatch)"]
  FILTER --> EP["Minimal API Endpoint / Static & SPA Fallback"]
```

## Auth, Email Confirmation & Redis Rate-Limiting Sequence

```mermaid
sequenceDiagram
  actor User
  participant API as "AuthEndpoints"
  participant RL as "RedisAccountRateLimiter"
  participant Redis as "Redis (Lua Script)"
  participant Auth as "AuthService & PasswordValidator"
  participant HIBP as "HibpCompromisedPasswordChecker"
  participant DB as "SQL Server (Identity + EmailOutbox)"

  User->>API: "POST /api/stores/{slug}/auth/register"
  API->>RL: "EnforceAsync(register, slug, email, ip)"
  RL->>Redis: "EVAL SlidingWindowLuaScript (HMAC keys)"
  alt "Redis unavailable in Production"
    Redis-->>RL: "Disconnected / Error"
    RL-->>API: "Throw RateLimitServiceUnavailableException"
    API-->>User: "503 Service Unavailable (Fail-Closed)"
  else "Rate limit exceeded"
    Redis-->>RL: "Rejected + RetryAfter"
    API-->>User: "429 Too Many Requests"
  else "Allowed"
    API->>Auth: "RegisterCustomerAsync(storeId, command)"
    Auth->>Auth: "NFC Normalize + Rune Count (15..128) + Blocklist"
    Auth->>HIBP: "GET /range/{sha1Prefix5} (5s timeout, Add-Padding: true)"
    HIBP-->>Auth: "Suffix list / ServiceUnavailable"
    Auth->>DB: "Create User (EmailConfirmed=false) + Enqueue EmailOutboxMessage"
    Auth-->>API: "Result"
    API-->>User: "200 OK (Non-enumerating generic message)"
  end
```

## Customer Checkout Sequence (Lease & Inventory Reservation)

```mermaid
sequenceDiagram
  actor Customer
  participant API as "CustomerOrderEndpoints"
  participant Checkout as "CheckoutService"
  participant DB as "SQL Server"
  Customer->>API: "POST /checkout + Idempotency-Key"
  API->>Checkout: "CheckoutAsync(storeId, customerId, key, command)"
  Checkout->>DB: "Read Cart"
  Checkout->>Checkout: "Compute SHA-256 hash (incl. cart snapshot)"
  Checkout->>DB: "Insert CheckoutRequest(InProgress, Lease 60s) + SaveChanges"
  alt "Unique key collision"
    Checkout->>DB: "Load existing key (reclaim if lease expired / delete if 24h expired)"
    Checkout-->>API: "Replayed / Conflict / PayloadMismatch / Failed"
  else "Key claim acquired"
    Checkout->>DB: "BeginTransaction(ReadCommitted) + Load Store, Zone, Products, Inventory"
    Checkout->>Checkout: "Reserve inventory; create Order + OrderItems"
    Checkout->>DB: "SaveChanges + Commit (order, inventory, clear cart, claim Completed)"
    Checkout-->>API: "Created order"
  end
  API-->>Customer: "201 / 200 / 409 / 422 / 400"
```

## Durable EmailOutbox Flow (ADR-009)

```mermaid
flowchart LR
  TX["Auth / Identity Operation"] -->|"Transactional Insert"| OB[("SQL EmailOutboxMessages (Pending)")]
  BG["EmailOutboxBackgroundService"] -->|"Periodic Poll"| PROC["EmailOutboxProcessor (sp_getapplock + Lease)"]
  PROC -->|"Claim Due Batch"| OB
  PROC -->|"Send"| SENDER["IRetailFlowEmailSender (SmtpEmailSender)"]
  SENDER -->|"Success"| COMP["Mark Completed (Retain 30d)"]
  SENDER -->|"Transient Failure (< MaxAttempts)"| RETRY["Exponential Backoff + Re-queue"]
  SENDER -->|"MaxAttempts Exceeded"| DLQ["Mark DeadLettered (Retain 90d)"]
  RET["EmailOutboxRetentionBackgroundService"] -->|"Purge Expired"| OB
  HC["EmailOutboxHealthCheck (/health/ready)"] -->|"Stale >15m or DeadLettered >0 -> Degraded"| OB
```

## Order & Store Lifecycles

```mermaid
stateDiagram-v2
  state "OrderStatus" as OS {
    [*] --> Pending
    Pending --> Confirmed: "merchant confirm"
    Pending --> Rejected: "merchant reject"
    Pending --> Cancelled: "customer cancel / timeout"
    Confirmed --> Cancelled: "merchant or timeout where allowed"
    Confirmed --> Completed: "COD collected after Delivered/PickedUp"
    Rejected --> [*]
    Cancelled --> [*]
    Completed --> [*]
  }
```

FulfillmentStatus is tracked separately from OrderStatus. The domain transition rules are in `Order.AdvanceFulfillment`; do not merge them into one state machine.

```mermaid
stateDiagram-v2
  [*] --> PendingApproval
  PendingApproval --> Active: "Approve"
  PendingApproval --> Rejected: "Reject"
  Active --> Suspended: "Suspend"
  Suspended --> Active: "Approve / reactivate"
```

**Source anchors:** `Store.cs`, `Order.cs`, `CheckoutService.cs`, `ProductHostExtensions.cs`, `DependencyInjection.cs`, `AuthEndpoints.cs`, `RedisAccountRateLimiter.cs`, `HibpCompromisedPasswordChecker.cs`, `EmailOutboxProcessor.cs`, `EmailOutboxHealthCheck.cs`.
