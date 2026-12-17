# GitHub Actions CI & Supply Chain Security Pipelines

**آخر تحديث:** `2026-12-13` | **المرجع:** `main` @ `cef779c090f41db5b8f3c4068c9a9863ffa6cdb4`

**ملفات Workflows والمساعدات:**
- `.github/workflows/ci.yml` — `RetailFlow CI`
- `scripts/ci-shard-filters.sh` — تعريف فلاتر الشرائح الثلاث (`SHARD1_FILTER`, `SHARD2_FILTER`, `SHARD3_FILTER`)
- `.github/workflows/security-supply-chain.yml` — `Supply Chain Security`

## 1. Triggers, Permissions & Concurrency

كلا الملفين يُفعّل عند:
- `push` إلى `main` أو `feature/**`.
- `pull_request` إلى `main`.
- `workflow_dispatch`.

الصلاحيات الافتراضية `contents: read` (مع رفع `security-events: write` و`actions: read` لـ `codeql` فقط)، ومجموعات التزامن `ci-${{ github.ref }}` و`supply-chain-${{ github.ref }}` مع `cancel-in-progress: true`.

## 2. مخطط المسارين (CI & Supply Chain Security)

```mermaid
flowchart LR
    T["Trigger: push (main, feature/**), PR (main), workflow_dispatch"] --> CI_Build["ci.yml: build-and-test"]
    T --> CI_Shards["ci.yml: integration-shards (matrix 1..3)"]
    T --> FE_QG["ci.yml: frontend-quality-gates"]
    FE_QG --> FE_E2E["ci.yml: frontend-e2e (Playwright)"]
    T --> SC["security-supply-chain.yml"]

    subgraph CI_Build_Steps["build-and-test (ubuntu-24.04)"]
        C1["Checkout & Serena Guard"] --> C2["SQL Server 2022 Container"]
        C2 --> C3["Setup .NET & Restore Locked (10.0.16)"]
        C3 --> C4["Build Product Host & NuGet Vuln Scan"]
        C4 --> C5["Build Spikes & Apply 27 EF Migrations"]
        C5 --> C6["Domain Unit Tests (59) + Shard Coverage Guard"]
        C6 --> C7["IdentitySpike, SessionTransportSpike & Playwright Tests"]
    end

    subgraph CI_Shard_Steps["integration-shards (3 Parallel Runners)"]
        M1["Each shard: own SQL Server 2022 + scripts/ci-shard-filters.sh"] --> M2["dotnet test --blame-hang-timeout 60s -- xUnit.ParallelizeTestCollections=false"]
    end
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

### ج. `frontend-quality-gates` و`frontend-e2e`
- `frontend-quality-gates`: `npm ci`, `npm run typecheck`, `npm run lint`, `npm test`, `npm run build` داخل `web/`.
- `frontend-e2e`: يعتمد على `frontend-quality-gates` ويعمل افتراضياً (`if: ${{ vars.PLAYWRIGHT_E2E_ENABLED != 'false' }}`) على `ubuntu-24.04` (بمهلة `25m` وصلاحيات `contents: read` ودون أي `secrets.*` مطلوبة). يطلق حاويتي SQL Server 2022 (`retailflow-e2e-sql`) وRedis 8 المثبت بالبصمة (`@sha256:e490f9a6ba3361161b216cfd6f2fc4126c6e41d63b4c3611fb36dd3f14757030`)، ويبني حزمة المنتج عبر `./scripts/publish-product.ps1`، ويولد شهادة TLS/DataProtection وأسرار تشغيل مؤقتة محجوبة بـ `::add-mask::`، ويشغل `RetailFlow.E2E.Seeder` (`--self-test` ثم البذر المعزول)، ويطلق `RetailFlow.Api.dll` في وضع `Production` على `https://127.0.0.1:56062` مع فحص `/health/ready`، ثم ينفذ `npm run e2e` ويرفع `frontend-e2e-diagnostics` وينظف الحاويات والعملية والشهادة في `if: always()`.

> **آخر تحقق فعلي في CI:** Run `49094358173` (`2026-12-13`، `7m 27s`) اجتاز `build-and-test` (`2m 52s`) و`frontend-quality-gates` (`49s`) والـ 3 `integration-shards` (`5m 7s`, `4m 27s`, `7m 27s`) بنجاح كامل.
> **تحقق `WP-QA-01` المحلي (`2026-12-14`):** اجتازت حزمة E2E الكاملة المعزولة (`20/20` Playwright + Axe-Core، `182/182` Vitest، `10/10` `e2e-env.test.ts`، `7/7` `E2EDatabaseGuard`) محلياً؛ ويبقى تشغيل وظيفة `frontend-e2e` المحدّثة في GitHub Actions معلقاً حتى رفع PR.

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
- أُضيفت بنية `frontend-e2e` المعزولة في `.github/workflows/ci.yml` (`WP-QA-01`، مع `if: ${{ vars.PLAYWRIGHT_E2E_ENABLED != 'false' }}`)، ويبقى التحقق الفعلي من تشغيلها داخل GitHub Actions معلقاً حتى رفع التغييرات.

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
