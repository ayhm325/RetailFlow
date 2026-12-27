# SEC-SUPPLY-01 — تقييم أمن سلسلة توريد البرمجيات وخط الـ CI


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## Current source archive update — 2026-12-09

The active `.github/workflows/security-controls.yml` (replacing the retired duplicate `security-supply-chain.yml`, removed `2026-12-27`) has separate jobs for: Gitleaks, the .NET CycloneDX SBOM, `npm audit --audit-level=high` and a web CycloneDX SBOM from `web/package-lock.json` (`npm sbom` + JSON/`bom-ref` validator), PR dependency review, and the `RetailFlow Security Gate` aggregator. CodeQL (`actions`, `csharp`, `javascript-typescript`, `python`) is managed via **GitHub CodeQL Default Setup**. All external Actions are pinned to full commit SHAs. Actions which had used Node 20 have been upgraded to Node 24-compatible releases (Gitleaks v3, Anchore SBOM v0.24.4, checkout v7, setup-dotnet v6, setup-node v7, upload-artifact v7). Anchore internal artifact/release uploads are disabled so the workflow retains `contents: read` and uploads via the dedicated artifact action. Repository-level secret scanning/Push Protection toggles, required branch-protection checks, artifact attestation/provenance, and deployment DAST remain separate operational controls. See [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md).

---


**المعرف:** `SEC-SUPPLY-01` (والمتابعة في `SEC-SUPPLY-02`)  
**المرجع المعياري:** `NIST SP 800-218 v1.1 (SSDF)` + `OWASP ASVS 5.0.0 (V13, V15)` + `OWASP GitHub Actions Security Cheat Sheet`  
**الفرع / Commit المرجعي:** `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`)  
**تاريخ التقييم:** `2026-12-04`

---

## 1. تقييم الفحص الحالي في الـ CI (`dotnet list package --vulnerable`)

أضيف إلى [ci.yml](file:///c:/Users/ayhm3/source/RetailFlow/.github/workflows/ci.yml#L86-L93):
```yaml
VULN_OUT=$(dotnet list RetailFlow.slnx package --vulnerable --include-transitive)
echo "$VULN_OUT"
if echo "$VULN_OUT" | grep -qE "has the following vulnerable packages|Critical|High"; then
  echo "Vulnerable NuGet packages detected."
  exit 1
fi
```
- **التحقق الفعلي:**
  - تم تنفيذه في GitHub Actions Run `47126900449` (Step 8: **success**) ومحلياً على `8e026c4` (**0 vulnerable packages**).
  - على `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`): تمت إضافة حزمة `StackExchange.Redis` `3.5.0` في `src/RetailFlow.Infrastructure/RetailFlow.Infrastructure.csproj`، وتتوفر ملفات `packages.lock.json` في `src/RetailFlow.Api` و`src/RetailFlow.Infrastructure` و`tests/RetailFlow.Api.IntegrationTests`، وأظهر فحص `dotnet list package --vulnerable --include-transitive` نتيجة نظيفة (**0 vulnerable packages**).
  - يغطي التبعيات المباشرة والمتعدية (`--include-transitive`).
- **ملاحظات الدقة (Precision Findings):**
  1. تم اعتماد `packages.lock.json` لمشاريع Product Host والاختبارات (`SEC-SUPPLY-02`).
  2. **تحذير:** خلو الحزم من الثغرات المعروفة **لا يعني** خلو سلسلة التوريد من المخاطر؛ وتبقى ضوابط `SEC-SUPPLY-02` المدمجة في `.github/workflows/security-controls.yml` (مع GitHub CodeQL Default Setup) قيد التحقق المستمر في CI.

---

## 2. مصفوفة تقييم ضوابط سلسلة التوريد (Supply Chain Decision Table)

| الضابط (Control) | الحالة الحالية | الخطر | التوصية الهندسية (`SEC-SUPPLY-02`) | الاعتماديات |
|---|---|---|---|---|
| **NuGet Vulnerability Scan** | **Implemented (CI + Lockfiles)** (`StackExchange.Redis` `3.5.0`, `packages.lock.json` في `Api`/`Infrastructure`/`IntegrationTests`, نتيجة نظيفة `0` ثغرات) | منخفض | الإبقاء على الفحص الحتمي (`--locked-mode` + JSON) | لا يوجد |
| **GitHub Actions Permissions** | **Implemented (`contents: read`)** في [ci.yml:13-14](file:///c:/Users/ayhm3/source/RetailFlow/.github/workflows/ci.yml#L13-L14) | منخفض | الإبقاء على أقل صلاحية (`contents: read`) | لا يوجد |
| **Action Version Pinning** | **Implemented** (جميع Actions في `ci.yml` و`security-controls.yml` مثبتة على Full Commit SHA مع Node 24 runtimes) | منخفض | تحديث SHAs دورياً عبر Dependabot | موافقة المالك / Dependabot |
| **Secret Scanning & Push Protection** | **Implemented in CI (`Gitleaks v3`) / GitHub Settings Unverified** | متوسط | التحقق من تفعيل GitHub Secret Scanning + Push Protection على إعدادات المستودع | إعدادات المستودع |
| **SAST & Security Analyzers** | **Implemented via GitHub CodeQL Default Setup** (`actions`, `csharp`, `javascript-typescript`, `python`) | منخفض | مراجعة تنبيهات CodeQL في Security tab | لا يوجد |
| **SBOM Generation & Web SCA** | **Implemented in CI** (`Anchore CycloneDX` لـ `src/` + `@cyclonedx/cyclonedx-npm@7.0.1` لـ `web/` + `npm audit --audit-level=high`) | منخفض | مراجعة مخرجات SBOM وتنبيهات npm دورياً | لا يوجد |
| **Dependency Review (PRs)** | **Implemented in CI** (`actions/dependency-review-action` في `security-controls.yml`) | منخفض | ضبط Branch Protection لإلزام الفحص | إعدادات المستودع |
| **Container / DAST Scanning** | **Not Applicable / Deferred** | منخفض حالياً (لا توجد Dockerfile أو بيئة Staging حية) | يُفعّل عند إضافة Dockerfiles (`GAP-011`) أو بيئة نشر تجريبية | `GAP-011` |
| **Artifact Integrity / Provenance** | **Not Implemented** | متوسط | إضافة SLSA/GitHub Artifact Attestations عند بناء حزم النشر | `GAP-011` |
