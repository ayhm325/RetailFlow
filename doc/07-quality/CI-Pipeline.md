# GitHub Actions CI & Supply Chain Security Pipelines

**آخر تحديث:** `2026-12-09` | **المصدر:** `RetailFlow-Audit.zip` (بلا `.git`; لا يمكن إثبات branch/HEAD)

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
        S2["sbom (CycloneDX .NET src)"]
        S3["web-sbom (npm audit + CycloneDX web)"]
        S4["codeql C# + CodeQL JavaScript/TypeScript"]
        S5["dependency-review (PR only)"]
    end

    SC --> S1
    SC --> S2
    SC --> S3
    SC --> S4
```

## 3. تفاصيل `ci.yml` (`build-and-test` على `ubuntu-24.04`)

1. Checkout (`actions/checkout@v7.0.1`, مثبت على full commit SHA).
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

- `secret-scan`: فحص الأسرار عبر `gitleaks/gitleaks-action@v3.0.0` (Node 24) مع `fetch-depth: 0`، ومثبت على full commit SHA.
- `sbom`: استعادة `RetailFlow.slnx --locked-mode` وتوليد CycloneDX JSON (`retailflow-product-sbom.cdx.json`) لمجلد `src` عبر `anchore/sbom-action@v0.24.4` (Node 24، مثبت على SHA كامل). تم تعطيل رفع الـ artifact وإرفاق release assets من داخل Anchore، ثم يرفع `actions/upload-artifact@v7.0.2` الملف كـ artifact منفصل؛ بذلك لا يحتاج job إلى `contents: write`.
- `web-sbom`: Node.js 24 + `npm audit --audit-level=high` على `web/package-lock.json` ثم `@cyclonedx/cyclonedx-npm@7.0.1 --package-lock-only --validate` ورفع `retailflow-web-sbom-cyclonedx`. لا ينفذ هذا job `npm ci` أو تثبيت dependencies الخاصة بالتطبيق؛ يجلب أداة CycloneDX بإصدار مثبت عبر `npx` ويضبط `npm_config_ignore_scripts=true` لتعطيل lifecycle scripts أثناء جلب الأداة.
- `codeql`: تحليل SAST لـ C# عبر `github/codeql-action@v4.39.5` (full commit SHA pinned) ببناء `RetailFlow.slnx --configuration Release --no-restore`.
- `codeql-web`: تحليل منفصل بلغة `javascript-typescript` عبر `github/codeql-action@v4.39.5` (full commit SHA pinned) مع `build-mode: none` دون تثبيت dependencies؛ يعتمد على تحليل الملفات المصدرية ولا يحتاج إلى تشغيل package lifecycle scripts.
- يستخدم `actions/checkout@v7.0.1` (`3d3c42e5aac5ba805825da76410c181273ba90b1`)، و`actions/setup-dotnet@v6.1.0` (`0f4a354dd5547a28c70b7853dbd95d5b67886e73`)، و`actions/setup-node@v7.2.0` (`8fccf151e3ba8038c300f83b40c8fd1e94f9c5ce`)، و`actions/upload-artifact@v7.0.2` (`cf430e030ddbb5b0abf93d22962f4752f3646cd9`)، و`gitleaks/gitleaks-action@v3.0.0` (`e0c47f4f8be36e29cdc102c57e68cb5cbf0e8d1e`)، و`anchore/sbom-action@v0.24.4` (`dfcb83b97731532d72be422cbc51ee64adb6fd56`)؛ جميعها مثبتة على full commit SHA. CodeQL Action `v4.39.5` مثبت على `915412ff23e8b7659517e607487dbeae018f2934`، وDependency Review `v5.0.1` مثبت على `bbc44d14a204704ccc493733616cd1e93a0321ec`. يجب إبقاء التحديثات الأمنية ضمن Dependabot أو مراجعة دورية لأن تثبيت SHA لا يتحرك تلقائيًا.
- `dependency-review`: يعمل على `pull_request` فقط عبر `actions/dependency-review-action@v5.0.1`.

## 5. ما لا يفعله الـ workflows الحالية

- لا يوجد deploy إلى staging أو production.
- لا يوجد DAST أو smoke test لبيئة Production فعلية.
- لا يوجد artifact منشور لملف OpenAPI.
- لا يوجد `dotnet format --verify-no-changes` gate في `ci.yml`.
- لا يشغل CI خادم Redis حي لاختبارات `RedisAccountRateLimiter` (الاختبارات تستخدم المسار المهيأ في الاختبارات).
- `npm audit --audit-level=high` يغلق CI عند وجود advisory High/Critical؛ لا يثبت خلو الاعتماديات من الثغرات غير المعروفة أو سلامة Registry نفسها.
- إعداد CodeQL/SBOM في المصدر لا يثبت نجاح تشغيل هذه الوظائف؛ يلزم التحقق من أحدث GitHub Actions run بعد رفع التغييرات.
- لا تزال Browser E2E الخاصة بـ Product Host مشروطة بتفعيل `PLAYWRIGHT_E2E_ENABLED` وإعداد بيئة/أسرار اختبار مناسبة.

لا تستخدم هذا الملف للقول إن آخر CI نجح؛ هو وصف Workflow source.

## 6. صيانة Action runtimes وتثبيت الإصدارات

تمت ترقية Actions في `security-supply-chain.yml` التي كانت تعمل بـ Node 20 إلى إصدارات Node 24. حذّر ناشر Gitleaks من توقف `gitleaks-action@v2` على GitHub-hosted runners في 23 سبتمبر 2026 (وفق إعلان GitHub النهائي)، وأصدر v3 بRuntime Node 24؛ لذلك أصبح v3 مستخدماً. كما تمت ترقية checkout/setup-dotnet/setup-node/upload-artifact إلى الإصدارات نفسها المستخدمة في CI الرئيسي. جميع المراجع مثبتة على commit SHA كامل مع تعليق tag/نسخة قابل للمراجعة. راجع [Gitleaks Action v3 release notes](https://github.com/gitleaks/gitleaks-action/releases/tag/v3.0.0) و[GitHub Actions metadata syntax](https://docs.github.com/en/actions/reference/workflows-and-actions/metadata-syntax).


## Source archive update — 2026-12-09

أُضيفت وظيفتا `web-sbom` و`codeql-web` إلى `.github/workflows/security-supply-chain.yml`، ويستخدم إعداد Node في workflow إصدار `24` لأن `web/package.json` يقبل `^22.22.2 || ^24.15.0 || >=26.0.0`. كما رُقّيت Actions القديمة في supply-chain workflow إلى runtimes متوافقة مع Node 24 وثُبتت جميعها بـ full commit SHA، مع تعطيل الرفع الداخلي في Anchore والإبقاء على artifact upload منفصل بصلاحيات أقل. لم يتم تشغيل Actions على هذه النسخة المحلية؛ لذلك لا تعتبر وظائف npm audit أو CodeQL أو Web SBOM ناجحة حتى تظهر نتيجة Run فعلية. `web-sbom` يتعامل مع lockfile مباشرةً ولا ينفذ `npm ci`؛ جلب أداة CycloneDX يتم بإصدار مثبت مع تعطيل lifecycle scripts. يبقى `npm ci` مطلوباً في مسار المطور/CI الخاص ببناء الواجهة واختبارها.
