# SEC-SUPPLY-01 — تقييم أمن سلسلة توريد البرمجيات وخط الـ CI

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
  2. **تحذير:** خلو الحزم من الثغرات المعروفة **لا يعني** خلو سلسلة التوريد من المخاطر؛ وتبقى ضوابط `SEC-SUPPLY-02` المدمجة في `.github/workflows/security-supply-chain.yml` قيد التحقق المستمر في CI.

---

## 2. مصفوفة تقييم ضوابط سلسلة التوريد (Supply Chain Decision Table)

| الضابط (Control) | الحالة الحالية | الخطر | التوصية الهندسية (`SEC-SUPPLY-02`) | الاعتماديات |
|---|---|---|---|---|
| **NuGet Vulnerability Scan** | **Implemented (CI + Lockfiles)** (`StackExchange.Redis` `3.5.0`, `packages.lock.json` في `Api`/`Infrastructure`/`IntegrationTests`, نتيجة نظيفة `0` ثغرات) | منخفض | الإبقاء على الفحص الحتمي (`--locked-mode` + JSON) | لا يوجد |
| **GitHub Actions Permissions** | **Implemented (`contents: read`)** في [ci.yml:13-14](file:///c:/Users/ayhm3/source/RetailFlow/.github/workflows/ci.yml#L13-L14) | منخفض | الإبقاء على أقل صلاحية (`contents: read`) | لا يوجد |
| **Action Version Pinning** | **Partial** (`actions/checkout@v4`, `setup-dotnet@v4`, `cache@v4`, `upload-artifact@v4` تستخدم tags بدل commit SHA) | متوسط (Supply chain tag hijacking) | تثبيت جميع Actions على **Full Commit SHA** مع تعليق الإصدار | موافقة المالك / Dependabot |
| **Secret Scanning & Push Protection** | **Not Verified / Not in CI** | عالٍ (احتمال تسرب مفاتيح أو سلاسل اتصال في PRs) | تفعيل GitHub Secret Scanning + Push Protection وإضافة `gitleaks` في CI | إعدادات المستودع / حزمة `SEC-SUPPLY-02` |
| **SAST & Security Analyzers** | **Not Implemented** | متوسط-عالٍ | تفعيل `.NET Security Analyzers` (`AnalysisMode=All` / `SecurityCodeScan` أو GitHub CodeQL لـ C#) | حزمة `SEC-SUPPLY-02` |
| **SBOM Generation** | **Not Implemented** | متوسط (`SSDF PS.3` / الامتثال) | توليد CycloneDX/SPDX SBOM كـ Build Artifact في CI | حزمة `SEC-SUPPLY-02` |
| **Dependency Review (PRs)** | **Not Implemented** | متوسط | إضافة `actions/dependency-review-action` على `pull_request` | حزمة `SEC-SUPPLY-02` |
| **Container / DAST Scanning** | **Not Applicable / Deferred** | منخفض حالياً (لا توجد Dockerfile أو بيئة Staging حية) | يُفعّل عند إضافة Dockerfiles (`GAP-011`) أو بيئة نشر تجريبية | `GAP-011` |
| **Artifact Integrity / Provenance** | **Not Implemented** | متوسط | إضافة SLSA/GitHub Artifact Attestations عند بناء حزم النشر | `GAP-011` |
