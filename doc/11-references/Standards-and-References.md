# المعايير والمراجع الرسمية وسجل التوثيق المعتمد (Official Documentation Register)

**تاريخ التحديث:** 2026-12-09  
**النطاق:** RetailFlow Product Host (`.NET 10` / `ASP.NET Core 10` / `EF Core 10` / `SQL Server 2022`)  
**سياسة الاعتماد:** لا تُستخدم مدونات عشوائية أو نصائح عامة كمعيار قبول. ترتيب الاحتكام: (1) متطلبات `OWASP ASVS 5.0.0`، (2) سلوك المنصة الرسمي في `Microsoft Learn` لإصدار `10.0`، (3) إرشادات التنفيذ في `OWASP Cheat Sheet Series`، (4) المعايير التشفيرية والبروتوكولية في `NIST` و`IETF`، (5) الدليل التنفيذي في كود واختبارات RetailFlow.

---

## 1. المعايير الأمنية الأساسية (Security Standards & Risk Frameworks)

| المعيار | الإصدار المعتمد | تاريخ الإصدار / الحالة | الدور في RetailFlow | الرابط الرسمي |
|---|---|---|---|---|
| **OWASP ASVS** | `5.0.0` (`v5.0.0_release`) | 2025-05-30 (Stable — SHA-256 CSV: `6124dba176dc563f66363a11ae0c47f9b86b8a4a84c66a793670bd196ed86cd5`) | المعيار الأساسي لتحويل الأمن إلى متطلبات قابلة للتنفيذ والاختبار (`V1–V17`؛ `V6.3.8` مصنّف `L3` ومختار كضابط أقوى في `D-04`) | https://github.com/OWASP/ASVS/tree/v5.0.0 |
| **OWASP WSTG** | `v4.2` | Stable | منهجية اختبار الاختراق والتحقق الأمني (`WSTG-v42-*` — Account Enumeration في `D-04`) | https://owasp.org/www-project-web-security-testing-guide/ |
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
| Identity Configuration | `aspnetcore-10.0` | `PasswordOptions`, `LockoutOptions`, `SignInOptions.RequireConfirmedEmail`, `SecurityStampValidatorOptions` (`D-03`) | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0 |
| Identity `PasswordHasherOptions.CompatibilityMode` | `aspnetcore-10.0` | التوافق مع تنسيقات التجزئة (مع مراعاة تنسيق `v1.` المخصص في `RetailFlowPasswordHasher`) | https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.passwordhasheroptions.compatibilitymode?view=aspnetcore-10.0 |
| ASP.NET Core Authentication | `aspnetcore-10.0` | Schemes, `ClaimsPrincipal`, `AuthenticationHandler` | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/?view=aspnetcore-10.0 |
| Multi-factor Authentication (MFA) | `aspnetcore-10.0` | `amr=mfa`, TOTP flow, `mfa_enrolled` separation | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/mfa?view=aspnetcore-10.0 |
| TOTP QR Code Setup | `aspnetcore-10.0` | إعداد تطبيقات المصادقة لـ `PlatformAdmin` وStore users | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-enable-qrcodes?view=aspnetcore-10.0 |
| Passkeys / WebAuthn | `aspnetcore-10.0` | Phishing-resistant MFA (`D-05` — يتطلب PoC مع مراعاة قيود Identity وعدم نسخ Blazor UI) | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys?view=aspnetcore-10.0 |
| Identity `IUserPasskeyStore<TUser>` | `aspnetcore-10.0` | واجهة تخزين Passkeys للتكامل مع `ScopedUserStore` في PoC (`D-05`) | https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.iuserpasskeystore-1?view=aspnetcore-10.0 |
| Policy-based Authorization | `aspnetcore-10.0` | سياسات `Customer`, `MerchantOwner`, `PlatformAdmin`, `PlatformAdminEnrollment` | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0 |
| Role-based Authorization | `aspnetcore-10.0` | أدوار `AppRole` وحماية `RoleClaimType` | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/roles?view=aspnetcore-10.0 |
| Resource-based Authorization | `aspnetcore-10.0` | التحقق من ملكية المورد ومنع BOLA/IDOR داخل المتجر | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0 |
| Cookie Authentication | `aspnetcore-10.0` | `__Host-RetailFlow.Session`, `ITicketStore`, `CookieAuthenticationEvents` | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0 |
| API Endpoint Authentication Behavior | `aspnetcore-10.0` | إرجاع `401`/`403` في Minimal APIs مع Cookie Auth دون Redirect | https://learn.microsoft.com/en-us/aspnet/core/security/authentication/api-endpoint-auth?view=aspnetcore-10.0 |
| Data Protection Overview & Configuration | `aspnetcore-10.0` | `PersistKeysToDbContext`, `CertificateXmlEncryptor`, X.509, Key Rotation, Confirmation Tokens (`D-03`) | https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0 |
| Data Protection Key Management | `aspnetcore-10.0` | انتهاء المفاتيح وتدويرها عبر Instances متعددة | https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-management |
| Anti-Request Forgery (CSRF / SameSite) | `aspnetcore-10.0` | `X-CSRF`, Fetch Metadata, `IAntiforgery` للـ React SPA | https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0 |
| CORS Security | `aspnetcore-10.0` | سياسة Same-Origin (`ADR-007`) ورفض `AllowAnyOrigin` | https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0 |
| Enforce HTTPS & HSTS | `aspnetcore-10.0` | `UseHsts()`, `UseHttpsRedirection()` | https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl?view=aspnetcore-10.0 |
| Rate Limiting Middleware | `aspnetcore-10.0` | `PartitionedRateLimiter` وحدود المسارات الحساسة | https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0 |
| Proxy & Load Balancer (Forwarded Headers) | `aspnetcore-10.0` | `UseForwardedHeaders()`, `KnownProxies`, `KnownNetworks` | https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0 |
| Safe Storage of App Secrets | `aspnetcore-10.0` | عزل أسرار الإنتاج عن مستودع Git | https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0 |
| `System.Net.Mail.SmtpClient` | `.NET 10` | غير موصى به للتطوير الجديد؛ يظل مستخدماً حالياً حتى استبداله في Stage 3 (`D-06`) | https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient |

### ب. EF Core 10 & SQL Server 2022 Security

| الموضوع | الإصدار المستهدف | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|---|
| EF Core SQL Queries & Raw SQL | `efcore-10.0` | منع SQLi ومعايير `FromSqlInterpolated` / `ExecuteSqlInterpolated` | https://learn.microsoft.com/en-us/ef/core/querying/sql-queries |
| EF Core Concurrency Conflicts | `efcore-10.0` | `RowVersion`, `DbUpdateConcurrencyException`, Checkout/Cart/Session | https://learn.microsoft.com/en-us/ef/core/saving/concurrency |
| EF Core Transactions | `efcore-10.0` | حدود المعاملات الصريحة وحالات Rollback/Commit uncertainty | https://learn.microsoft.com/en-us/ef/core/saving/transactions |
| EF Core Saving & `ExecuteUpdate` | `efcore-10.0` | استخدام `ExecuteUpdateAsync`/`ExecuteDeleteAsync` دون تجاوز الضوابط | https://learn.microsoft.com/en-us/ef/core/saving/ |
| SQL Server Security Documentation | `sql-server-ver16` (2022) | Principals, Least Privilege, Encryption, Auditing | https://learn.microsoft.com/en-us/sql/relational-databases/security |
| SQL Server 2022 Editions & Features | `sql-server-ver16` (2022) | مقارنة طبعات Standard/Enterprise لدعم TDE وتشغير النسخ (`D-07`) | https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2022 |
| Encrypt Connections & Strict Encryption (TDS 8.0) | `sql-server-ver16` (2022) | `Encrypt=True`, `TrustServerCertificate=False`, وتقييم `TDS 8.0` Strict Encryption (`D-07`) | https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/tds-8 |
| Transparent Data Encryption (TDE) | `sql-server-ver16` (2022) | تشفير ملفات DB وسجل المعاملات والنسخ المأخوذة من قواعد TDE (`D-07`) | https://learn.microsoft.com/en-us/sql/relational-databases/security/encryption/transparent-data-encryption |
| SQL Server Backup Encryption | `sql-server-ver16` (2022) | تشفير النسخ الاحتياطية المستقل عند تبريره بفصل المهام (`D-07`) | https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/backup-encryption |
| SQL Server Audit | `sql-server-ver16` (2022) | تدقيق الدخول وتغييرات الأدوار والصلاحيات والإعدادات (`D-07`) | https://learn.microsoft.com/en-us/sql/relational-databases/security/auditing/sql-server-audit-database-engine |
| Row-Level Security (RLS) | `sql-server-ver16` (2022) | تقييم إضافي لـ Multi-Tenant (يُقيّم مع Connection Pooling قبل الاعتماد) | https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security?view=sql-server-ver16 |
| SQL Server Backup & Restore | `sql-server-ver16` (2022) | قاعدة: لا تكتمل استراتيجية النسخ الاحتياطي دون Restore Drill فعلي (`D-07`) | https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/back-up-and-restore-of-sql-server-databases |

---


### ج. Redis, CI Supply Chain & OpenTelemetry

| الموضوع | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|
| Redis TLS | تشفير transport بين Product Host وRedis خارج Development؛ رفض plaintext في startup validation | https://redis.io/docs/latest/operate/oss_and_stack/management/security/encryption/ |
| Redis ACL | named service identity، تعطيل `default`، وتقييد key patterns والأوامر التي يحتاجها rate limiter | https://redis.io/docs/latest/operate/oss_and_stack/management/security/acl/ |
| GitHub Code Scanning Setup Types | اختيار Default Setup أو Advanced Setup؛ لا تخلط بين SARIF upload من workflow وبين Default Setup | https://docs.github.com/en/code-security/concepts/code-scanning/setup-types |
| GitHub SARIF upload and Default Setup | سبب رفض CodeQL SARIF عندما يكون Default Setup مفعلًا؛ يجب أن تكون جهة واحدة مسؤولة عن CodeQL analysis | https://docs.github.com/en/code-security/reference/code-scanning/sarif-files/troubleshoot-sarif-uploads/default-setup-enabled |
| npm SBOM | توليد CycloneDX من package-lock عبر `npm sbom` | https://docs.npmjs.com/cli/commands/npm-sbom/ |
| OpenTelemetry .NET Logs | إضافة log provider وتوصيل OTLP exporter مع resource attributes | https://opentelemetry.io/docs/languages/dotnet/logs/getting-started-aspnetcore/ |

## 3. سلسلة OWASP Cheat Sheet Series (الممارسات العملية)

- **Identity & Auth:** [Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html) | [Multifactor Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Multifactor_Authentication_Cheat_Sheet.html) | [Passkey Security](https://cheatsheetseries.owasp.org/cheatsheets/Passkeys_Security_Cheat_Sheet.html) | [Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) | [Forgot Password](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html) | [Email Validation & Verification](https://cheatsheetseries.owasp.org/cheatsheets/Email_Validation_and_Verification_Cheat_Sheet.html)
- **Authorization & Multi-Tenancy:** [Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html) | [Multi-Tenant Security](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html) | [IDOR Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html) | [Business Logic Security](https://cheatsheetseries.owasp.org/cheatsheets/Business_Logic_Security_Cheat_Sheet.html)
- **Session & Browser:** [Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) | [CSRF Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html) | [XSS Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html) | [HTTP Security Headers](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html) | [CSP](https://cheatsheetseries.owasp.org/cheatsheets/Content_Security_Policy_Cheat_Sheet.html) | [CORS Security](https://cheatsheetseries.owasp.org/cheatsheets/CORS_Security_Cheat_Sheet.html)
- **API, Injection & Data:** [REST Security](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html) | [Injection Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Injection_Prevention_Cheat_Sheet.html) | [SQL Injection Prevention](https://cheatsheetseries.owasp.org/cheatsheets/SQL_Injection_Prevention_Cheat_Sheet.html) | [Input Validation](https://cheatsheetseries.owasp.org/cheatsheets/Input_Validation_Cheat_Sheet.html) | [Database Security](https://cheatsheetseries.owasp.org/cheatsheets/Database_Security_Cheat_Sheet.html)
- **Crypto & Secrets:** [Cryptographic Storage](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html) | [Secrets Management](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html) | [Key Management](https://cheatsheetseries.owasp.org/cheatsheets/Key_Management_Cheat_Sheet.html) | [TLS](https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html)
- **Ops, CI & Tech:** [Logging](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html) | [Error Handling](https://cheatsheetseries.owasp.org/cheatsheets/Error_Handling_Cheat_Sheet.html) | [Vulnerable Dependency Management](https://cheatsheetseries.owasp.org/cheatsheets/Vulnerable_Dependency_Management_Cheat_Sheet.html) | [GitHub Actions Security](https://cheatsheetseries.owasp.org/cheatsheets/GitHub_Actions_Security_Cheat_Sheet.html) | [SBOM / Dependency Graph](https://cheatsheetseries.owasp.org/cheatsheets/Dependency_Graph_SBOM_Cheat_Sheet.html) | [.NET Security](https://cheatsheetseries.owasp.org/cheatsheets/DotNet_Security_Cheat_Sheet.html) | [React Security](https://cheatsheetseries.owasp.org/cheatsheets/React_Security_Cheat_Sheet.html) | [Threat Modeling](https://cheatsheetseries.owasp.org/cheatsheets/Threat_Modeling_Cheat_Sheet.html)

---

## 4. المعايير التشفيرية والبروتوكولية والامتثال (NIST, IETF, Expert & Jordan PDPL)

| المعيار | الإصدار / التاريخ | الاستخدام في RetailFlow | الرابط الرسمي |
|---|---|---|---|
| **NIST SP 800-63B-4** | Final — July 2025 (Accessed `2026-12-04`) | §3.1.1.1 (Password Authenticators), §3.1.1.2 (Password Verifiers: Unicode code points, NFC, blocklists, no composition/periodic rotation), AALs, MFA, Re-authentication (`D-01`, `D-02`, `D-03`, `D-05`) | https://pages.nist.gov/800-63-4/sp800-63b.html |
| **NIST SP 800-53 Rev. 5** | Final Upd. 1 (Accessed `2026-12-04`) | `AC-6` (Least Privilege), `SC-8` (Transmission), `SC-12`/`SC-13` (Keys/Crypto), `CP-9`/`CP-10` (Backup/Recovery) (`D-07`) | https://csrc.nist.gov/pubs/sp/800/53/r5/upd1/final |
| **CIS Microsoft SQL Server 2022 Benchmark** | Expert Reference (Accessed `2026-12-04`) | مرجع تصلب SQL Server 2022 (التحقق من الإصدار المنشور وتوثيق الاستثناءات — `D-07`) | https://www.cisecurity.org/benchmark/microsoft_sql_server |
| **NIST SP 800-57 Part 1 Rev. 5** | Final (Accessed `2026-12-04`) | إدارة مفاتيح التشفير والشهادات (`D-07`, `GAP-004`) | https://csrc.nist.gov/pubs/sp/800/57/pt1/r5/final |
| **W3C Web Authentication Level 3** | W3C Specification (Accessed `2026-12-04`) | مراسم WebAuthn و`UP`/`UV` والتحقق على الخادم (`D-05`) | https://www.w3.org/TR/webauthn-3/ |
| **RFC 6238** | May 2011 | خوارزمية TOTP (`TotpCryptoHelper.cs`) | https://www.rfc-editor.org/rfc/rfc6238.html |
| **RFC 9110 — HTTP Semantics** | June 2022 (Accessed `2026-12-04`) | دلالات `200 OK`، `201 Created`، `202 Accepted`، و`409 Conflict` (`D-04`) | https://www.rfc-editor.org/rfc/rfc9110.html |
| **RFC 9325 / 9852 / 10015** | 2022–2026 | أفضل ممارسات TLS 1.3 وإيقاف آليات TLS 1.2 القديمة | https://www.rfc-editor.org/rfc/rfc9852.html |
| **RFC 9700 / RFC 10017** | Conditional (2025–2026) | أمن OAuth 2.0 (شرطي عند إدخال OAuth/OIDC فقط) | https://www.rfc-editor.org/rfc/rfc9700.html |
| **Have I Been Pwned — Pwned Passwords API v3** | Expert Reference (Accessed `2026-12-04`) | فحص كلمات المرور المخترقة عبر `k-Anonymity` + `Add-Padding: true` (`D-02` — https://haveibeenpwned.com/Passwords) | https://haveibeenpwned.com/API/v3 |
| **NIST Privacy Framework** | `v1.0` (Accessed `2026-12-04`) | إطار حوكمة خبير للخصوصية وتقليل المخاطر (`D-08` — ليس تشريعاً أردنياً) | https://www.nist.gov/privacy-framework |
| **قانون حماية البيانات الشخصية الأردني** | Law No. 24 of 2023 (Accessed `2026-12-04`) | المواد `4–15` (الأساس القانوني، الموافقة، النقل عبر الحدود) والمادة `20` (إشعار الخرق `24h`/`72h`) — يُرجع للنص الرسمي في الجريدة الرسمية وMoDEE (`D-06`, `D-08`) | https://modee.gov.jo/EN/Pages/FAQs |
| **التشريعات التنفيذية الأردنية لحماية البيانات (2025)** | نظام حقوق أصحاب البيانات `68/2025` (`15` يوم عمل / `10` أيام شكوى)، نظام الإفصاح `28/2025`، تعليمات التدابير الأمنية والتقنية والتنظيمية `2025` (`DPIA` والمراجعة الدورية)، ونظام وحدة حماية البيانات `95/2025` | المرجع التنظيمي الملزم لحقوق أصحاب البيانات، `DPIA`، `DPO`/المسؤول، والمراجعة الدورية (التحقق من النص العربي الرسمي قبل التطبيق — `D-08`) | https://modee.gov.jo/EN/Pages/FAQs |
| **MailKit (jstedfast/MailKit)** | Official Repository (Accessed `2026-12-04`) | خيار عميل SMTP فقط إذا برره متطلب فعلي (التحقق من الإصدارات والتوافق قبل الاعتماد — `D-06`) | https://github.com/jstedfast/MailKit |
| **StackExchange.Redis (`3.5.0`)** | Official Docs / NuGet (Accessed `2026-12-04`) | عميل Redis المعتمد للحد الموزّع للطلبات (`RedisAccountRateLimiter` — `D-01`) مع `LuaScript` ذري | https://stackexchange.github.io/StackExchange.Redis/ |
| **Amazon SES** | Developer Docs (Accessed `2026-12-04`) | مرشح مزود معاملاتي مُدار للتقييم في PoC (`D-06`) | https://docs.aws.amazon.com/ses/ |
| **Twilio SendGrid** | Official Docs (Accessed `2026-12-04`) | مرشح مزود معاملاتي مُدار للتقييم في PoC (`D-06`) | https://www.twilio.com/docs/sendgrid |
| **Azure Communication Services Email** | Official Docs (Accessed `2026-12-04`) | مرشح مزود معاملاتي مُدار للتقييم في PoC (`D-06`) | https://learn.microsoft.com/en-us/azure/communication-services/concepts/email/email-overview |
| **Google Email Sender Requirements** | Official Guidance (Accessed `2026-12-04`) | متطلبات مصادقة المرسل (`SPF`/`DKIM`/`DMARC`) والتسليم مع التمييز حسب حجم الإرسال (`D-06`) | https://support.google.com/a/answer/81126 |

---

## 5. مراجع التوثيق المعماري
- **C4 Model:** https://c4model.com/diagrams و https://c4model.com/introduction
- **UK DfE Architecture Documentation:** https://ddt.beta.education.gov.uk/guides/architecture-documentation
- **Thoughtworks Enterprise Architecture Playbook (ADRs):** https://www.thoughtworks.com/content/dam/thoughtworks/documents/report/thoughtworks-enterprise-architecture-playbook.pdf


## Source hardening references added — 2026-12-09
| GitHub Actions runtime compatibility | Gitleaks Action v3 release — https://github.com/gitleaks/gitleaks-action/releases/tag/v3.0.0 | Node 24 migration؛ v2 يتوقف على GitHub-hosted runners بعد 2026-09-23 وفق إعلان GitHub النهائي بتاريخ 2026-09-23. |
| GitHub Actions JavaScript runtime metadata | GitHub Actions metadata syntax — https://docs.github.com/en/actions/reference/workflows-and-actions/metadata-syntax | التحقق من `runs.using: node24` على الـ Actions المستخدمة. |
| Anchore SBOM Action | Anchore SBOM Action v0.24.4 — https://github.com/anchore/sbom-action/releases/tag/v0.24.4 | Node 24 runtime؛ تم تعطيل upload الداخلي واستخدام `actions/upload-artifact` مع إبقاء `contents: read`. |
| GitHub Actions secure use | Secure use reference — https://docs.github.com/en/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions | Least-privilege permissions, immutable full-length SHA pinning, review/update cadence. |

| الموضوع | المرجع الرسمي | التطبيق في RetailFlow |
|---|---|---|
| HTTP `If-Match` strong comparison, wildcard and conditional requests | RFC 9110 §13.1.1 — https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1 | `IfMatchHeaderParser` و`IfMatchPrecondition` للـ Cart وOrders وMerchant Catalog (categories/products/inventory) وDelivery Zones؛ Weak tags لا تحقق If-Match، والقائمة تُحلل بـ `TryParseStrictList` حتى لا تُهمل الأجزاء المشوهة. |
| ASP.NET Core strict Entity-Tag list parsing | Microsoft API Reference — https://learn.microsoft.com/en-us/dotnet/api/microsoft.net.http.headers.entitytagheadervalue.tryparsestrictlist?view=aspnetcore-10.0 | Parsing صارم لـ `If-Match` مع رفض header list غير الصالح بدل قبول الأجزاء السليمة وحدها. |
| Health check endpoint authorization and response customization | Microsoft ASP.NET Core Health Checks (.NET 10) — https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0 | إبقاء liveness عامّاً وخالياً من dependencies، تقليل readiness response وحماية التفاصيل بسياسة Admin. |
| CodeQL language/build-mode configuration | GitHub CodeQL workflow configuration — https://docs.github.com/en/code-security/reference/code-scanning/workflow-configuration-options | إضافة تحليل `javascript-typescript` مع `build-mode: none` إلى جانب C#. |
| CodeQL Action release and maintenance | GitHub CodeQL Action `v4.39.5` (2026-11-24) — https://github.com/github/codeql-action/blob/main/CHANGELOG.md and https://github.com/github/codeql-action | مثبت في workflow على commit `915412ff23e8b7659517e607487dbeae018f2934`؛ full SHA must be periodically updated. |
| NPM vulnerability audit | npm CLI `npm audit` — https://docs.npmjs.com/cli/v10/commands/npm-audit/ | فحص lockfile للواجهة مع threshold `high` في CI. |
| Web dependency inventory (SBOM) | CycloneDX npm CLI — https://github.com/CycloneDX/cyclonedx-node-npm | توليد CycloneDX JSON للـ web lockfile ونشره كـ artifact. |
| Password and authenticator guidance | NIST SP 800-63B-4 — https://csrc.nist.gov/pubs/sp/800/63/B/4/final | يبقى مرجعاً لسياسة كلمات المرور وMFA؛ لا يعني أن MFA لجميع الأدوار أُنجز. |
| Application security verification | OWASP ASVS 5.0.0 — https://owasp.org/www-project-application-security-verification-standard/ | هدف Level 2 وفق قرار المالك؛ هذه التغييرات لا تشكل شهادة امتثال أو إعادة احتساب للمصفوفة. |
---

## 6. Commerce Platform and Multi-Tenancy References

تُستخدم هذه المراجع لتصميم الاتجاه متعدد القطاعات في [Commerce Reference Architecture Study](../02-architecture/Commerce-Reference-Architecture-Study.md). هي مراجع سلوك/أنماط وليست تصريحاً بنسخ Source Code أو Database schema:

| المصدر | المرجع | استخدامه في RetailFlow |
|---|---|---|
| Microsoft Learn | [Tenancy models](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models) | تقييم shared database مقابل database-per-tenant وhybrid بحسب العزل والتكلفة والتشغيل. |
| Shopify Developer | [Product](https://shopify.dev/docs/api/admin-graphql/latest/objects/Product), [ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/ProductVariant) | فصل Product / Options / Variants وسلوك السعر والمخزون والوسائط على مستوى Variant. |
| nopCommerce | [Product attributes](https://docs.nopcommerce.com/en/running-your-store/catalog/products/product-attributes.html), [Multi-store](https://docs.nopcommerce.com/en/getting-started/advanced-configuration/multi-store.html) | مرجع تنفيذ .NET لسمات المنتج وتركيبات الخيارات وتعدد المتاجر. |
| Virto Commerce | [Catalog module](https://github.com/VirtoCommerce/vc-module-catalog), [Product variations](https://virtocommerce.com/features/product-variations) | مرجع لخصائص Catalog الديناميكية والتصنيفات والقيم والاختلافات. |

**Licensing boundary:** لا يُعاد استخدام كود nopCommerce أو Virto Commerce أو أي Schema dump دون مراجعة الرخصة والإسناد والالتزامات القانونية. يعتمد RetailFlow الأنماط والمفاهيم بعد تصميمها بشكل مستقل.
