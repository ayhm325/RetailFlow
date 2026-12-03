# المعايير والمراجع الرسمية وسجل التوثيق المعتمد (Official Documentation Register)

**تاريخ التحديث:** 2026-12-03  
**النطاق:** RetailFlow Product Host (`.NET 10` / `ASP.NET Core 10` / `EF Core 10` / `SQL Server 2022`)  
**سياسة الاعتماد:** لا تُستخدم مدونات عشوائية أو نصائح عامة كمعيار قبول. ترتيب الاحتكام: (1) متطلبات `OWASP ASVS 5.0.0`، (2) سلوك المنصة الرسمي في `Microsoft Learn` لإصدار `10.0`، (3) إرشادات التنفيذ في `OWASP Cheat Sheet Series`، (4) المعايير التشفيرية والبروتوكولية في `NIST` و`IETF`، (5) الدليل التنفيذي في كود واختبارات RetailFlow.

---

## 1. المعايير الأمنية الأساسية (Security Standards & Risk Frameworks)

| المعيار | الإصدار المعتمد | تاريخ الإصدار / الحالة | الدور في RetailFlow | الرابط الرسمي |
|---|---|---|---|---|
| **OWASP ASVS** | `5.0.0` (`v5.0.0_release`) | 2025-05-30 (Stable — SHA-256 CSV: `6124dba176dc563f66363a11ae0c47f9b86b8a4a84c66a793670bd196ed86cd5`) | المعيار الأساسي لتحويل الأمن إلى متطلبات قابلة للتنفيذ والاختبار (`V1–V17`) | https://github.com/OWASP/ASVS/releases/tag/v5.0.0_release |
| **OWASP WSTG** | `v4.2` | Stable | منهجية اختبار الاختراق والتحقق الأمني (`WSTG-v42-*`) | https://owasp.org/www-project-web-security-testing-guide/v42/ |
| **OWASP Top 10** | `2025` | أحدث نسخة منشورة حتى 2026-12-03 | مرجع فهم المخاطر العامة (ليس بديلاً عن ASVS) | https://top10.owasp.org/ |
| **OWASP API Security Top 10** | `2023` | 2023 (Stable) | مرجع مخاطر API وMulti-Tenant (`API1` BOLA إلى `API10`) | https://api-security.owasp.org/editions/2023/en/0x00-header/ |
| **NIST SP 800-218 (SSDF)** | `v1.1` | Final (لا يُعتمد v1.2 Draft كمعيار نهائي) | إطار دورة التطوير الآمن وسلامة سلسلة التوريد | https://csrc.nist.gov/pubs/sp/800/218/final |

---

## 2. توثيق Microsoft الرسمي (.NET 10 / ASP.NET Core 10 / EF Core 10 / SQL Server 2022)

> **تنبيه الإصدار:** يستخدم RetailFlow إطار `.NET 10` (`LTS` مدعوم حتى 2028-11-14؛ `global.json` مثبت على `10.0.404`). لا تُنسخ أمثلة `.NET 11` تلقائياً دون التحقق من التوافق.

### أ. ASP.NET Core 10 Security, Identity, Authorization, Sessions & Data Protection

| الموضوع | الإصدار المستهدف | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|---|
| ASP.NET Core Security Topics | `aspnetcore-10.0` | المرجع الجذري لأمن Host وMiddleware | https://learn.microsoft.com/en-us/aspnet/core/security/?view=aspnetcore-10.0 |
| Introduction to ASP.NET Core Identity | `aspnetcore-10.0` | دورة حياة المستخدمين والرموز (`ScopedUserStore` / `ScopedRoleStore`) | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity?view=aspnetcore-10.0 |
| Identity Configuration | `aspnetcore-10.0` | `PasswordOptions`, `LockoutOptions`, `SecurityStampValidatorOptions` | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0 |
| ASP.NET Core Authentication | `aspnetcore-10.0` | Schemes, `ClaimsPrincipal`, `AuthenticationHandler` | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/?view=aspnetcore-10.0 |
| Multi-factor Authentication (MFA) | `aspnetcore-10.0` | `amr=mfa`, TOTP flow, `mfa_enrolled` separation | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/mfa?view=aspnetcore-10.0 |
| TOTP QR Code Setup | `aspnetcore-10.0` | إعداد تطبيقات المصادقة لـ `PlatformAdmin` وStore users | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-enable-qrcodes?view=aspnetcore-10.0 |
| Passkeys / WebAuthn | `aspnetcore-10.0` | تقييم Phishing-resistant MFA (مرحلة لاحقة مع مراعاة حدود Identity المدمج) | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys?view=aspnetcore-10.0 |
| Policy-based Authorization | `aspnetcore-10.0` | سياسات `Customer`, `MerchantOwner`, `PlatformAdmin`, `PlatformAdminEnrollment` | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0 |
| Role-based Authorization | `aspnetcore-10.0` | أدوار `AppRole` وحماية `RoleClaimType` | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/roles?view=aspnetcore-10.0 |
| Resource-based Authorization | `aspnetcore-10.0` | التحقق من ملكية المورد ومنع BOLA/IDOR داخل المتجر | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0 |
| Cookie Authentication | `aspnetcore-10.0` | `__Host-RetailFlow.Session`, `ITicketStore`, `CookieAuthenticationEvents` | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0 |
| API Endpoint Authentication Behavior | `aspnetcore-10.0` | إرجاع `401`/`403` في Minimal APIs مع Cookie Auth دون Redirect | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/api-endpoint-auth?view=aspnetcore-10.0 |
| Data Protection Overview & Configuration | `aspnetcore-10.0` | `PersistKeysToDbContext`, `CertificateXmlEncryptor`, X.509, Key Rotation | https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0 |
| Data Protection Key Management | `aspnetcore-10.0` | انتهاء المفاتيح وتدويرها عبر Instances متعددة | https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-management |
| Anti-Request Forgery (CSRF / SameSite) | `aspnetcore-10.0` | `X-CSRF`, Fetch Metadata, `IAntiforgery` للـ React SPA | https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0 |
| CORS Security | `aspnetcore-10.0` | سياسة Same-Origin (`ADR-007`) ورفض `AllowAnyOrigin` | https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0 |
| Enforce HTTPS & HSTS | `aspnetcore-10.0` | `UseHsts()`, `UseHttpsRedirection()` | https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl?view=aspnetcore-10.0 |
| Rate Limiting Middleware | `aspnetcore-10.0` | `PartitionedRateLimiter` وحدود المسارات الحساسة | https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0 |
| Proxy & Load Balancer (Forwarded Headers) | `aspnetcore-10.0` | `UseForwardedHeaders()`, `KnownProxies`, `KnownNetworks` | https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0 |
| Safe Storage of App Secrets | `aspnetcore-10.0` | عزل أسرار الإنتاج عن مستودع Git | https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0 |

### ب. EF Core 10 & SQL Server 2022 Security

| الموضوع | الإصدار المستهدف | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|---|
| EF Core SQL Queries & Raw SQL | `efcore-10.0` | منع SQLi ومعايير `FromSqlInterpolated` / `ExecuteSqlInterpolated` | https://learn.microsoft.com/en-us/ef/core/querying/sql-queries |
| EF Core Concurrency Conflicts | `efcore-10.0` | `RowVersion`, `DbUpdateConcurrencyException`, Checkout/Cart/Session | https://learn.microsoft.com/en-us/ef/core/saving/concurrency |
| EF Core Transactions | `efcore-10.0` | حدود المعاملات الصريحة وحالات Rollback/Commit uncertainty | https://learn.microsoft.com/en-us/ef/core/saving/transactions |
| EF Core Saving & `ExecuteUpdate` | `efcore-10.0` | استخدام `ExecuteUpdateAsync`/`ExecuteDeleteAsync` دون تجاوز الضوابط | https://learn.microsoft.com/en-us/ef/core/saving/ |
| SQL Server Security Documentation | `sql-server-ver16` (2022) | Principals, Least Privilege, Encryption, Auditing | https://learn.microsoft.com/en-us/sql/relational-databases/security |
| Encrypt Connections to SQL Server | `sql-server-ver16` (2022) | `Encrypt=True`, التحقق من الشهادة ومنع `TrustServerCertificate=True` في الإنتاج | https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/configure-sql-server-encryption?view=sql-server-ver16 |
| Transparent Data Encryption (TDE) | `sql-server-ver16` (2022) | تشفير ملفات DB والنسخ الاحتياطية على مستوى التخزين | https://learn.microsoft.com/en-us/sql/relational-databases/security/encryption/transparent-data-encryption?view=sql-server-ver16 |
| SQL Server Audit | `sql-server-ver16` (2022) | تدقيق الوصول والتعديلات على قاعدة البيانات | https://learn.microsoft.com/en-us/sql/relational-databases/security/auditing/sql-server-audit-database-engine |
| Row-Level Security (RLS) | `sql-server-ver16` (2022) | تقييم إضافي لـ Multi-Tenant (يُقيّم مع Connection Pooling قبل الاعتماد) | https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security?view=sql-server-ver16 |
| SQL Server Backup & Restore | `sql-server-ver16` (2022) | قاعدة: لا تكتمل استراتيجية النسخ الاحتياطي دون اختبار استعادة فعلي | https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/back-up-and-restore-of-sql-server-databases/ |

---

## 3. سلسلة OWASP Cheat Sheet Series (الممارسات العملية)

- **Identity & Auth:** [Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html) | [Multifactor Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Multifactor_Authentication_Cheat_Sheet.html) | [Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) | [Forgot Password](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html) | [Email Validation & Verification](https://cheatsheetseries.owasp.org/cheatsheets/Email_Validation_and_Verification_Cheat_Sheet.html)
- **Authorization & Multi-Tenancy:** [Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html) | [Multi-Tenant Security](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html) | [IDOR Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html) | [Business Logic Security](https://cheatsheetseries.owasp.org/cheatsheets/Business_Logic_Security_Cheat_Sheet.html)
- **Session & Browser:** [Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) | [CSRF Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html) | [XSS Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html) | [HTTP Security Headers](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html) | [CSP](https://cheatsheetseries.owasp.org/cheatsheets/Content_Security_Policy_Cheat_Sheet.html) | [CORS Security](https://cheatsheetseries.owasp.org/cheatsheets/CORS_Security_Cheat_Sheet.html)
- **API, Injection & Data:** [REST Security](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html) | [Injection Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Injection_Prevention_Cheat_Sheet.html) | [SQL Injection Prevention](https://cheatsheetseries.owasp.org/cheatsheets/SQL_Injection_Prevention_Cheat_Sheet.html) | [Input Validation](https://cheatsheetseries.owasp.org/cheatsheets/Input_Validation_Cheat_Sheet.html) | [Database Security](https://cheatsheetseries.owasp.org/cheatsheets/Database_Security_Cheat_Sheet.html)
- **Crypto & Secrets:** [Cryptographic Storage](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html) | [Secrets Management](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html) | [Key Management](https://cheatsheetseries.owasp.org/cheatsheets/Key_Management_Cheat_Sheet.html) | [TLS](https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html)
- **Ops, CI & Tech:** [Logging](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html) | [Error Handling](https://cheatsheetseries.owasp.org/cheatsheets/Error_Handling_Cheat_Sheet.html) | [Vulnerable Dependency Management](https://cheatsheetseries.owasp.org/cheatsheets/Vulnerable_Dependency_Management_Cheat_Sheet.html) | [GitHub Actions Security](https://cheatsheetseries.owasp.org/cheatsheets/GitHub_Actions_Security_Cheat_Sheet.html) | [SBOM / Dependency Graph](https://cheatsheetseries.owasp.org/cheatsheets/Dependency_Graph_SBOM_Cheat_Sheet.html) | [.NET Security](https://cheatsheetseries.owasp.org/cheatsheets/DotNet_Security_Cheat_Sheet.html) | [React Security](https://cheatsheetseries.owasp.org/cheatsheets/React_Security_Cheat_Sheet.html) | [Threat Modeling](https://cheatsheetseries.owasp.org/cheatsheets/Threat_Modeling_Cheat_Sheet.html)

---

## 4. المعايير التشفيرية والبروتوكولية (NIST & IETF)

| المعيار | الإصدار / التاريخ | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|---|
| **NIST SP 800-63B-4** | Final — July 2025 | سياسات كلمات المرور، MFA، دورة حياة أدوات المصادقة، والاسترداد | https://csrc.nist.gov/pubs/sp/800/63/B/4/final |
| **NIST SP 800-57 Part 1 Rev. 5** | Final (لا يُعتمد Rev. 6 Draft كمعيار نهائي) | إدارة مفاتيح التشفير، التوليد، التخزين، التدوير، والنسخ الاحتياطي | https://csrc.nist.gov/pubs/sp/800/57/pt1/r5/final |
| **RFC 6238** | May 2011 | خوارزمية TOTP (`TotpCryptoHelper.cs`) | https://www.rfc-editor.org/rfc/rfc6238.html |
| **RFC 9325** | November 2022 | أفضل ممارسات TLS | https://www.rfc-editor.org/info/rfc9325/ |
| **RFC 9852** | — | اشتراط TLS 1.3 للبروتوكولات والاتصالات الحديثة | https://www.rfc-editor.org/rfc/rfc9852.html |
| **RFC 10015** | July 2026 (حدّث RFC 9325) | إيقاف آليات Key Exchange القديمة في TLS 1.2 | https://www.rfc-editor.org/rfc/rfc10015.html |
| **RFC 9700** | — | أمن OAuth 2.0 (شرطي عند إدخال OAuth/OIDC فقط) | https://www.rfc-editor.org/rfc/rfc9700.html |
| **RFC 10017** | August 2026 | OAuth 2.0 لتطبيقات المتصفح (شرطي عند إدخال OAuth/OIDC فقط) | https://www.rfc-editor.org/rfc/rfc10017.html |

---

## 5. مراجع التوثيق المعماري
- **C4 Model:** https://c4model.com/diagrams و https://c4model.com/introduction
- **UK DfE Architecture Documentation:** https://ddt.beta.education.gov.uk/guides/architecture-documentation
- **Thoughtworks Enterprise Architecture Playbook (ADRs):** https://www.thoughtworks.com/content/dam/thoughtworks/documents/report/thoughtworks-enterprise-architecture-playbook.pdf
