# GitHub Actions CI & Supply Chain Security Pipelines

**آخر تحديث:** `2026-12-04` | **الفرع:** `feature/wp-b-supply-chain` | **HEAD:** `1a20b7a6d95e46837a7afdd270742c3213be1dcd`

**ملفات Workflows:**
- `.github/workflows/ci.yml` — `RetailFlow CI`
- `.github/workflows/security-supply-chain.yml` — `Supply Chain Security`

> [!WARNING]
> **Historical mapping snapshot — not a current-main compliance count.** This matrix was mapped to `feature/wp-b-supply-chain` / the 2026-12-04 evidence set. The current product baseline is `main` @ `7c6ebd4ed24c3358083140a1adc85f615a93e960` and includes the React/TypeScript client in `web/`. Reconcile applicability, evidence, tests, and CI run IDs against the current baseline before reusing any counts or marking requirements Verified. The current findings and remediation order are in [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md).

## 1. Triggers, Permissions & Concurrency

كلا الملفين يُفعّل عند:
- `push` إلى `main` أو `feature/**`.
- `pull_request` إلى `main`.
- `workflow_dispatch`.

الصلاحيات الافتراضية `contents: read` (مع رفع `security-events: write` و`actions: read` لـ `codeql` فقط)، ومجموعات التزامن `ci-${{ github.ref }}` و`supply-chain-${{ github.ref }}` مع `cancel-in-progress: true`.

## 2. مخطط المسارين (CI & Supply Chain Security)

```mermaid
flowchart LR
    T["Trigger: push (main, feature/**), PR (main), workflow_dispatch"] --> CI["ci.yml: build-and-test (ubuntu-24.04)"]
    T --> SC["security-supply-chain.yml"]

    subgraph CI_Steps["RetailFlow CI"]
        C1["Checkout & Serena Guard"] --> C2["SQL Server 2022 Container"]
        C2 --> C3["Setup .NET (global.json) & NuGet Cache"]
        C3 --> C4["Restore Locked & Build Product Host (Release)"]
        C4 --> C5["NuGet Vulnerability Scan (JSON)"]
        C5 --> C6["Build Experiments & Apply EF Migrations"]
        C6 --> C7["Domain Unit Tests (Release)"]
        C7 --> C8["Integration Tests: Coverage Guard + 3 Parallel Shards"]
        C8 --> C9["Experiments Tests & Playwright E2E"]
        C9 --> C10["Upload ci-test-diagnostics & Stop SQL"]
    end

    CI --> C1

    subgraph SC_Jobs["Supply Chain Security"]
        S1["secret-scan (Gitleaks)"]
        S2["sbom (CycloneDX on src)"]
        S3["codeql (SAST C# Release)"]
        S4["dependency-review (PR only)"]
    end

    SC --> S1
    SC --> S2
    SC --> S3
    SC --> S4
```

## 3. تفاصيل `ci.yml` (`build-and-test` على `ubuntu-24.04`)

1. Checkout (`actions/checkout@v4`).
2. التحقق من عدم تتبع `.serena/cache` أو `.serena/project.local.yml` في Git.
3. تشغيل SQL Server 2022 container مؤقت (`mcr.microsoft.com/mssql/server:2022-latest`) على منفذ `1433` مع كلمة مرور SA عشوائية masked، وتصدير `RETAILFLOW_CONNECTION`، `ConnectionStrings__RetailFlow`، `RETAILFLOW_TEST_SQLSERVER_CONNECTION`، `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE=localhost,1433`، و`RETAILFLOW_IDENTITY_SPIKE_CONNECTION`.
4. إعداد .NET SDK من `global.json` وتفعيل NuGet cache.
5. `dotnet tool restore --tool-manifest experiments/IdentitySpike/dotnet-tools.json`.
6. `dotnet restore RetailFlow.slnx --locked-mode` ثم `dotnet build RetailFlow.slnx --configuration Release --no-restore`.
7. فحص ثغرات NuGet عبر `dotnet list RetailFlow.slnx package --vulnerable --include-transitive --format json` وإفشال البناء عند وجود أي ثغرة.
8. بناء حلول التجارب (`IdentitySpike`، `SessionTransportSpike`، `SessionTransportSpike.Playwright`) في وضع `Release`.
9. تطبيق EF Core migrations (`dotnet-ef database update`) لكل من `IdentitySpike` و`SessionTicketDbContext` و`RetailFlowDbContext`.
10. تثبيت Playwright Chromium وOS dependencies (`playwright.ps1 install --with-deps chromium`).
11. تشغيل `RetailFlow.Domain.UnitTests` في وضع `Release`.
12. تشغيل `RetailFlow.Api.IntegrationTests` في **3 shards متوازية** بعد التحقق عبر Coverage Guard (`--list-tests`) من تطابق اتحاد الشرائح مع القائمة الكاملة دون تكرار أو نقص.
13. تشغيل اختبارات `IdentitySpike` و`SessionTransportSpike` و`SessionTransportSpike.PlaywrightTests`.
14. رفع `ci-test-diagnostics` (TRX، `console.log`، وPlaywright artifacts) عند `always()` وإزالة حاوية SQL عند `always()`.

## 4. تفاصيل `security-supply-chain.yml` (على `ubuntu-24.04`)

- `secret-scan`: فحص الأسرار عبر `gitleaks/gitleaks-action@v2` مع `fetch-depth: 0`.
- `sbom`: استعادة `RetailFlow.slnx --locked-mode` وتوليد CycloneDX JSON (`retailflow-product-sbom.cdx.json`) لمجلد `src` عبر `anchore/sbom-action@v0` ورفعه كـ artifact `retailflow-product-sbom-cyclonedx`.
- `codeql`: تحليل SAST لـ C# عبر `github/codeql-action@v3` ببناء `RetailFlow.slnx --configuration Release --no-restore`.
- `dependency-review`: يعمل على `pull_request` فقط عبر `actions/dependency-review-action@v5.0.1`.

## 5. ما لا يفعله الـ workflows الحالية

- لا يوجد deploy إلى staging أو production.
- لا يوجد DAST أو smoke test لبيئة Production فعلية.
- لا يوجد artifact منشور لملف OpenAPI.
- لا يوجد `dotnet format --verify-no-changes` gate في `ci.yml`.
- لا يشغل CI خادم Redis حي لاختبارات `RedisAccountRateLimiter` (الاختبارات المحلية/CI تستخدم المسار المهيأ في الاختبارات).

لا تستخدم هذا الملف للقول إن آخر CI نجح؛ هو وصف Workflow source.
