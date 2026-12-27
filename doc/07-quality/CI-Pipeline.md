# GitHub Actions CI & Supply Chain Security Pipelines

**آخر تحديث لمراجعة ملفات Workflow:** `2026-12-22` | **المرجع:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`

> تمت مراجعة ملفات Workflow على SHA الحالي فقط. هذا التحديث لا يشغل GitHub Actions ولا يثبت نجاح CI على هذا SHA؛ استخدم run ID وhead SHA من صفحة Actions عند إغلاق أي بوابة.

**ملفات Workflows والمساعدات الفعلية:**
- `.github/workflows/ci.yml` — `RetailFlow CI`
- `.github/workflows/security-controls.yml` — `RetailFlow Security and Supply Chain` (السير النشط الموصى به مع GitHub CodeQL Default Setup)
- `.github/workflows/security-supply-chain.yml` — `Supply Chain Security` (ملاحظة: ما زال موجوداً في `.github/workflows/` ويتشارك نفس `concurrency.group: supply-chain-${{ github.ref }}` مع `security-controls.yml`)
- `.github/workflows/mirror-redis-image.yml` — `Mirror CI Redis Image to GHCR`
- `scripts/ci-shard-filters.sh` و`scripts/ci-test-shard-partition.py` — توزيع الشرائح والتحقق من تغطية الاختبارات

## 1. Triggers, Permissions & Concurrency

- **`ci.yml` و`security-controls.yml`:** يُفعَّلان عند `push` إلى `main` و`feature/**` و`'fix/**'` و`security/**`، وعند `pull_request` على جميع الفروع (`'**'`)، و`workflow_dispatch`.
- **`security-supply-chain.yml`:** يُفعَّل عند `push` إلى `main` و`feature/**` و`'fix/**'` (لا يشمل `security/**`)، وعند `pull_request` على جميع الفروع (`'**'`)، و`workflow_dispatch`.

الصلاحيات الافتراضية `contents: read` (مع رفع `security-events: write` و`actions: read` لـ `codeql` في `security-supply-chain.yml` فقط)، ومجموعات التزامن `ci-${{ github.ref }}` و`supply-chain-${{ github.ref }}` مع `cancel-in-progress: true`.

## 2. مخطط المسارين (CI & Supply Chain Security)

```mermaid
flowchart LR
    T["Trigger: push (main, feature/**, fix/**, security/**), PR (**), workflow_dispatch"] --> CI_Build["ci.yml: build-and-test"]
    T --> CI_Shards["ci.yml: integration-shards (matrix 1..3)"]
    T --> CI_Redis["ci.yml: redis-integration (Redis 8 TLS)"]
    T --> FE_QG["ci.yml: frontend-quality-gates"]
    FE_QG --> FE_E2E["ci.yml: frontend-e2e (Playwright matrix 1..3)"]
    CI_Build --> WIN["ci.yml: windows-powershell-51-publish"]
    CI_Shards --> WIN
    FE_QG --> WIN
    WIN --> PUB["ci.yml: publish-product-artifact"]
    PUB --> GATE["ci.yml: release-gate"]
    CI_Redis --> GATE
    FE_E2E --> GATE
    T --> SC["security-controls.yml / security-supply-chain.yml"]
```

## 3. تفاصيل `ci.yml`

### أ. `build-and-test` (`ubuntu-24.04`)
1. Checkout (`actions/checkout@v7.0.1`, مثبت على full commit SHA) والتحقق من عدم تتبع `.serena/cache` أو `.serena/project.local.yml`.
2. تشغيل SQL Server 2022 container مؤقت (`mcr.microsoft.com/mssql/server:2022-latest`) على منفذ `1433` وتصدير متغيرات الاتصال الموثقة.
3. إعداد .NET SDK من `global.json` وتفعيل NuGet cache واستعادة أدوات `experiments/IdentitySpike/dotnet-tools.json`.
4. `dotnet restore RetailFlow.slnx --locked-mode` ثم `dotnet build RetailFlow.slnx --configuration Release --no-restore`.
5. فحص ثغرات NuGet عبر `dotnet list RetailFlow.slnx package --vulnerable --include-transitive --format json` (يجب أن يعيد `0` ثغرات).
6. بناء حلول التجارب (`IdentitySpike`, `SessionTransportSpike`, `SessionTransportSpike.Playwright`) وتطبيق EF Core migrations (`dotnet-ef database update`) على SQL Server.
7. تثبيت Playwright Chromium وتشغيل `RetailFlow.Domain.UnitTests` (`59/59`).
8. التحقق عبر **Coverage Guard** (`--list-tests` مع `scripts/ci-shard-filters.sh`) من تطابق اتحاد الشرائح الثلاث (`545` اختبار تكامل) مع القائمة الكاملة دون تكرار أو نقص.
9. تشغيل اختبارات `IdentitySpike` و`SessionTransportSpike` و`SessionTransportSpike.PlaywrightTests`، ورفع `ci-test-diagnostics`.

### ب. `integration-shards` (Matrix `[1, 2, 3]` على 3 Runners منفصلة)
- كل Shard (`1`, `2`, `3`) يعمل على Runner مستقل وحاوية SQL Server 2022 مستقلة لمنع اختناق الموارد.
- ينفذ `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --configuration Release --no-build --blame-hang-timeout 60s --filter "$FILTER" -- xUnit.ParallelizeTestCollections=false`.
- يرفع diagnostics خاصة بكل Shard عند `always()` (`ci-integration-shard-<n>-diagnostics`).

### ج. `redis-integration`, `frontend-quality-gates`, `frontend-e2e`, `publish-product-artifact`, و`release-gate`
- `redis-integration`: يشغّل حاويتي SQL Server 2022 وRedis 8 TLS (`scripts/ci-start-redis-tls.sh`)، ويطبّق الترحيلات، وينفذ اختبارات `Category=LiveRedis` في `RetailFlow.Api.IntegrationTests`.
- `frontend-quality-gates`: `npm ci`, `npm run typecheck`, `npm run lint`, `npm test`, `npm run build` داخل `web/`.
- `frontend-e2e`: يعتمد على `frontend-quality-gates` ويعمل **إلزامياً بدون شرط تخطي** على مصفوفة من 3 شرائح (`matrix.shard: [1, 2, 3]`) على `ubuntu-24.04` (بمهلة `25m` وصلاحيات `contents: read`). يطلق حاويتي SQL Server 2022 (`retailflow-e2e-sql`) وRedis 8 TLS (`retailflow-e2e-redis`)، ويبني حزمة المنتج عبر `./scripts/publish-product.ps1`، ويولد شهادة TLS/DataProtection وأسرار تشغيل مؤقتة، ويشغل `RetailFlow.E2E.Seeder`، ويطلق `RetailFlow.Api.dll` في وضع `Production` على `https://127.0.0.1:56062` مع فحص `/health/ready`، ثم ينفذ `npx playwright test --shard=${{ matrix.shard }}/3` ويرفع `frontend-e2e-shard-${{ matrix.shard }}-diagnostics` (`retention-days: 14`).
- `windows-powershell-51-publish` و`publish-product-artifact` و`release-gate`: يتحققان من توافق النشر على Windows PowerShell 5.1 وتجميع artifact الإنتاج ونجاح `PublishedArtifactIntegrationTests`، ثم تتحقق `release-gate` من نجاح جميع الوظائف السبع.

## 4. تفاصيل `security-controls.yml` و`security-supply-chain.yml` (على `ubuntu-24.04`)

- **`security-controls.yml` (`RetailFlow Security and Supply Chain`):** يشغّل `secret-scan` (`gitleaks-action@v3.0.0`)، و`sbom` (`anchore/sbom-action@v0.24.4` على `src/`)، و`web-sbom` (`npm audit --audit-level=high` + `npm sbom --sbom-format=cyclonedx --package-lock-only` + سكربت التحقق من البنية)، و`dependency-review` (على PR)، و`security-gate` (على PR). يتعمد حذف وظائف CodeQL SARIF لأن GitHub CodeQL Default Setup مفعّل على المستودع.
- **`security-supply-chain.yml`:** يضم نفس الفحوصات بالإضافة إلى وظيفتي `codeql` (C#) و`codeql-web` (JS/TS) و`web-sbom` عبر `@cyclonedx/cyclonedx-npm@7.0.1`. (تنبيه هندسي: يتشارك هذا الملف نفس `concurrency.group: supply-chain-${{ github.ref }}` مع `security-controls.yml`، مما قد يسبب إلغاء متبادل عند التشغيل المتزامن).
- جميع الـ Actions مثبتة على full commit SHA.

## 5. ما لا يفعله الـ workflows الحالية

- لا يوجد deploy إلى staging أو production.
- لا يوجد DAST أو smoke test لبيئة Production فعلية.
- لا يوجد artifact منشور لملف OpenAPI.
- لا يوجد `dotnet format --verify-no-changes` gate في `ci.yml`.
- `npm audit --audit-level=high` يغلق CI عند وجود advisory High/Critical؛ لا يثبت خلو الاعتماديات من الثغرات غير المعروفة أو سلامة Registry نفسها.
- إعداد CodeQL/SBOM في المصدر لا يثبت نجاح تشغيل هذه الوظائف؛ يلزم التحقق من أحدث GitHub Actions run بعد رفع التغييرات.

لا تستخدم هذا الملف للقول إن آخر CI نجح؛ هو وصف Workflow source.

## 6. صيانة Action runtimes وتثبيت الإصدارات

تمت ترقية Actions في `security-supply-chain.yml` التي كانت تعمل بـ Node 20 إلى إصدارات Node 24. حذّر ناشر Gitleaks من توقف `gitleaks-action@v2` على GitHub-hosted runners في 23 سبتمبر 2026 (وفق إعلان GitHub النهائي)، وأصدر v3 بRuntime Node 24؛ لذلك أصبح v3 مستخدماً. كما تمت ترقية checkout/setup-dotnet/setup-node/upload-artifact إلى الإصدارات نفسها المستخدمة في CI الرئيسي. جميع المراجع مثبتة على commit SHA كامل مع تعليق tag/نسخة قابل للمراجعة. راجع [Gitleaks Action v3 release notes](https://github.com/gitleaks/gitleaks-action/releases/tag/v3.0.0) و[GitHub Actions metadata syntax](https://docs.github.com/en/actions/reference/workflows-and-actions/metadata-syntax).

## 7. سياسة صيانة مرآة Redis في GHCR (`WP-CI-01`)

تعتمد وظيفتا `redis-integration` و`frontend-e2e` في `.github/workflows/ci.yml` على السكربت المركزي `scripts/ci-pull-redis-image.sh` لسحب صورة Redis 8 من المرآة العامة في GHCR (`ghcr.io/ayhm325/retailflow-ci-redis`) بالبصمة غير القابلة للتغيير (`@sha256:...`)، مع إعادة محاولة محدودة للأخطاء الشبكية العابرة (`429`/`5xx`/انقطاع الشبكة) وفشل فوري لأخطاء المصادقة أو البصمة المفقودة، ثم تشغيل الحاوية عبر `docker run --pull=never` والتحقق من `PING -> PONG` وإصدار Redis 8.

**سجل مطابقة البصمات الحالي:**

| الإصدار | المعمارية | بصمة المصدر (`docker.io/library/redis`) | بصمة `linux/amd64` | بصمة الهدف (`ghcr.io/ayhm325/retailflow-ci-redis`) |
|---|---|---|---|---|
| `8.12.2` | Multi-arch OCI Index (`linux/amd64` + بقية المعماريات) | `sha256:e490f9a6ba3361161b216cfd6f2fc4126c6e41d63b4c3611fb36dd3f14757030` | `sha256:4c66dca3c1a2ef28c0f5967e7a12302740a331785af5d39450e02d024b234177` | `sha256:e490f9a6ba3361161b216cfd6f2fc4126c6e41d63b4c3611fb36dd3f14757030` |

**إجراء التحديث المعتمد (بدون انجراف صامت):**
1. اختيار إصدار Redis صريح من Docker Hub.
2. استخراج وتوثيق بصمة OCI Index غير القابلة للتغيير وبصمة `linux/amd64`.
3. تشغيل `.github/workflows/mirror-redis-image.yml` (`workflow_dispatch`) بصلاحية `packages: write`، وببيانات اعتماد Docker Hub للقراءة فقط (`vars.DOCKERHUB_USERNAME` و`secrets.DOCKERHUB_TOKEN`) و`GITHUB_TOKEN`.
4. التحقق من نشر الصورة متعددة المعماريات (`skopeo copy --all --preserve-digests`)، وإثبات التشغيل (`PING -> PONG`) وإمكانية السحب العام بدون مصادقة.
5. تحديث البصمة المثبتة في `scripts/ci-pull-redis-image.sh` و`.github/workflows/ci.yml` ضمن مراجعة وتعديل متعقب.
6. تشغيل `redis-integration` و`frontend-e2e` بالكامل قبل الدمج.
7. الاحتفاظ بسجل المطابقة بين بصمة المصدر وبصمة GHCR في هذا الجدول.

**ملاحظة الإعداد لمرة واحدة في GitHub (إذا كانت الحزمة جديدة):**
- عند أول نشر للحزمة `ghcr.io/ayhm325/retailflow-ci-redis` تحت حساب شخصي، تكون الحزمة `Private` افتراضياً؛ يجب تغيير رؤيتها إلى `Public` لمرة واحدة من إعدادات الحزمة في GitHub UI (`https://github.com/users/ayhm325/packages/container/retailflow-ci-redis/settings`) حتى تتمكن وظائف CI من السحب بدون بيانات اعتماد.
- لتجنب حدود Docker Hub في workflow النسخ، يُنصح بتكوين المتغير `DOCKERHUB_USERNAME` والسر `DOCKERHUB_TOKEN` (PAT بصلاحية قراءة فقط) في إعدادات المستودع؛ ولا تُمرر هذه البيانات أبداً إلى وظائف CI العادية.


## Source archive update — 2026-12-09

أُضيفت وظيفتا `web-sbom` و`codeql-web` إلى `.github/workflows/security-supply-chain.yml`، ويستخدم إعداد Node في workflow إصدار `24` لأن `web/package.json` يقبل `^22.22.2 || ^24.15.0 || >=26.0.0`. كما رُقّيت Actions القديمة في supply-chain workflow إلى runtimes متوافقة مع Node 24 وثُبتت جميعها بـ full commit SHA، مع تعطيل الرفع الداخلي في Anchore والإبقاء على artifact upload منفصل بصلاحيات أقل. لم يتم تشغيل Actions على هذه النسخة المحلية؛ لذلك لا تعتبر وظائف npm audit أو CodeQL أو Web SBOM ناجحة حتى تظهر نتيجة Run فعلية. `web-sbom` يتعامل مع lockfile مباشرةً ولا ينفذ `npm ci`؛ جلب أداة CycloneDX يتم بإصدار مثبت مع تعطيل lifecycle scripts. يبقى `npm ci` مطلوباً في مسار المطور/CI الخاص ببناء الواجهة واختبارها.
