# سجل المعايير الرسمية ومراجع الممارسة الأمنية — RetailFlow

**Version:** 1.0  
**تاريخ التحقق:** 2026-12-09  
**Baseline:** main @ 7c6ebd4ed24c3358083140a1adc85f615a93e960  
**مرتبط بـ:** [Security Assessment and Remediation Plan](../06-security/Security-Assessment-and-Remediation-Plan.md)

## 1. سياسة اختيار المراجع

لا نختار مكتبة أو نمط حماية لأن مقالًا وصفه بأنه "أفضل ممارسة". نعتمد التسلسل التالي:

1. **Normative requirement:** معيار OWASP ASVS 5.0.0؛ هو قائمة المتطلبات الأمنية التي سنقيس عليها.
2. **Test methodology:** OWASP WSTG v4.2؛ يستخدم لبناء سيناريوهات اختبار عملية.
3. **Official platform behavior:** Microsoft Learn لإصدارات .NET 10 / ASP.NET Core 10 / EF Core 10 / SQL Server 2022.
4. **Security engineering guidance:** OWASP Cheat Sheet Series وNIST للقرارات المتعلقة بالمصادقة والتشفير ودورة التطوير.
5. **Practitioner verification:** PortSwigger Web Security Academy لتصميم اختبارات Access Control وIDOR وAuthentication؛ لا يستبدل النص الرسمي ولا يمنح شهادة امتثال.
6. **Product evidence:** RetailFlow source code + test methods + CI run على نفس SHA + evidence من Staging/Production-like.

**اختيار الإصدار:** نثبت ASVS 5.0.0 كنسخة مستقرة للهدف الحالي. لا نستبدلها تلقائيًا بمواد Draft أو bleeding-edge قبل قرار إصدار وتحديث المصفوفة. لا نستخدم أمثلة ASP.NET Core 11 لتبرير سلوك ASP.NET Core 10 دون إثبات التوافق.

## 2. المعايير الرسمية (Normative Standards)

| المرجع | النسخة/الحالة | ماذا يحدد؟ | كيف نستخدمه في RetailFlow؟ |
|---|---|---|---|
| [OWASP ASVS](https://github.com/OWASP/ASVS/tree/v5.0.0) | 5.0.0 Stable | متطلبات تحقق أمن التطبيقات، فصول V1–V17 | خط الأساس لقبول متطلبات L1/L2 المنطبقة؛ لا يعني اختيار الهدف تحقيقه |
| [OWASP API Security Top 10](https://owasp.org/API-Security/editions/2023/en/0x11-t10/) | 2023 Stable | مخاطر API مثل BOLA، Broken Authentication، BOPLA، Resource Consumption، BFLA، Misconfiguration، Inventory | ربط كل API endpoint بفاعل/مورد/متجر/صلاحية واختبار cross-tenant |
| [OWASP WSTG](https://owasp.org/www-project-web-security-testing-guide/v42/) | v4.2 Stable | منهجية اختبار الويب: AuthN/AuthZ/session/input/business logic/client-side/config | تحويل المخاطر إلى test cases يمكن إعادة تشغيلها |
| [NIST SP 800-218 SSDF](https://csrc.nist.gov/pubs/sp/800/218/final) | v1.1 Final | ممارسات دورة التطوير الآمن وسلسلة التوريد | ربط الأمن بالـ PR review، build provenance، dependencies، incident response |
| [NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html) | Revision 4 Final (2025) | Digital Identity: authenticators، lifecycle، phishing resistance، recovery | أساس قرار Merchant/Admin MFA وPasskeys وrecovery؛ لا ننسخ قواعد الإصدار السابق دون مراجعة |
| [IETF RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html) | 2023 | Problem Details for HTTP APIs | توحيد أخطاء API دون كشف stack traces أو أسرار |
| [ECMA-404 / RFC 8259](https://www.rfc-editor.org/rfc/rfc8259.html) | JSON | صياغة JSON | سلامة serialization ورفض content types/parsing الغامض |

### قرارات مرتبطة بالمعايير

- الهدف المعتمد في برنامج الأمن الموجود: ASVS 5.0.0 Level 2 + ضوابط Level 3 مختارة ومبررة. هذا **هدف** وليس إثبات امتثال.
- OWASP API Top 10 تصنيف مخاطر، وليس checklist بديلًا عن ASVS.
- WSTG يوفر طريقة تنفيذ الاختبار؛ نتيجة اختبار واحدة لا تغلق جميع متطلبات الفصل.
- NIST SP 800-63B-4 هو المرجع الأحدث لدورة حياة المصادقات ومقاومة التصيد؛ نستخدمه لتقييم passkeys وTOTP، وليس لفرض تغيير فوري قبل PoC وقرار المنتج.

## 3. Microsoft Learn — ASP.NET Core 10 و.NET 10

| المرجع الرسمي | الاستخدام العملي | Findings / WPs |
|---|---|---|
| [Prevent Cross-Site Request Forgery (XSRF/CSRF)](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0) | SameSite دفاع إضافي؛ browser-based attacks؛ custom headers وIAntiforgery trade-offs | R-05 / SEC-WP-04 |
| [Cookie Authentication](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0) | Cookie options، sliding expiration، ticket handling، sign-in/out | حماية الموجود في SqlSessionTicketStore؛ لا تستبدل server-side sessions دون سبب |
| [Data Protection Configuration](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0) | Persistent Key Ring، encryption at rest، application isolation، certificate protector | R-01 / SEC-WP-01 |
| [Data Protection Key Management](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-management?view=aspnetcore-10.0) | Key lifecycle، key expiration، retaining old keys for unprotect | R-01 / Rotation & Restore |
| [Policy-based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0) | Authorization policies and requirements | R-06 / SEC-WP-04 |
| [Resource-based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0) | Resource ownership checks بعد تحميل المورد | BOLA/BFLA review in SEC-WP-04 |
| [Rate Limiting Middleware](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) | Partitioned/global policies وقيود الحالة المحلية مع Scale-out | R-03 / SEC-WP-03 |
| [Proxy and Load Balancer Configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) | KnownProxies/KnownNetworks وForwarded Headers trust | R-04 / SEC-WP-03 |
| [Safe Storage of App Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0) | فصل secrets عن source control وإدارة الإعداد | R-01/R-02/R-11 |
| [ASP.NET Core OpenAPI](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0) | OpenAPI generation and build-time document generation | R-13 / SEC-WP-10 |
| [Customize OpenAPI Documents](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/customize-openapi?view=aspnetcore-10.0) | Transformers لتوثيق custom ProblemDetails fields | R-13 |

**مبدأ قرار CSRF:** لا نضيف Synchronizer Token أو نفتح CORS واسعًا تلقائيًا. نثبت نموذج Same-Origin الحالي على Browser tests أولًا، ونضيف آلية جديدة فقط إذا أظهر threat model/اختبار متكرر أن الضوابط الحالية غير كافية أو تغير نموذج النشر.

## 4. Microsoft Learn — EF Core 10 وSQL Server 2022

| المرجع الرسمي | الاستخدام | Findings / WPs |
|---|---|---|
| [EF Core Concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency) | RowVersion وDbUpdateConcurrencyException وoptimistic concurrency | R-10 / checkout-inventory tests |
| [EF Core Transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions) | Atomicity وحدود transaction وrollback | Checkout/Session/Inventory verification |
| [SQL Server Security](https://learn.microsoft.com/en-us/sql/relational-databases/security/) | Logins، users، roles، permissions، encryption، auditing | R-02 / SEC-WP-02 |
| [SQL Server 2022 TDS 8.0](https://learn.microsoft.com/en-us/sql/relational-databases/security/networking/tds-8) | تقييم Strict Encryption وتحقق TLS حسب بيئة الاستضافة والعملاء | R-02 |
| [Transparent Data Encryption (TDE)](https://learn.microsoft.com/en-us/sql/relational-databases/security/encryption/transparent-data-encryption) | تشفير Database files وtransaction logs؛ يتطلب حفظ الشهادات/المفاتيح | R-02 |
| [Backup Encryption](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/backup-encryption) | تشفير النسخ الاحتياطية وفصل مفاتيحها | R-02 |
| [SQL Server Audit](https://learn.microsoft.com/en-us/sql/relational-databases/security/auditing/sql-server-audit-database-engine) | تسجيل أحداث Database Engine وServer/Database audit specifications | R-02/R-09 |
| [Backup and Restore](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/back-up-and-restore-of-sql-server-databases) | النسخ والاستعادة والتحقق العملي | R-02 |

**ضابط التنفيذ:** لا نقرر TDE أو TDS 8.0 أو طريقة تخزين الشهادة قبل التحقق من SQL Server edition/hosting ونسخ العملاء وشهادات TLS. يجب أن توجد تجربة اتصال واختبار restore على نفس topology المراد نشره.

## 5. OWASP Cheat Sheet Series — إرشادات تنفيذ عملية

هذه المراجع تشرح كيف نطبق متطلبات ASVS في قرارات التصميم والتنفيذ. هي guidance وليست بديلًا عن الاختبارات:

| Cheat Sheet | ماذا نأخذ منها؟ | Findings |
|---|---|---|
| [Authorization Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html) | Deny by default، least privilege، permission checks لكل resource/action | Tenant/BOLA review، R-06 |
| [Insecure Direct Object Reference Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html) | ربط resource lookup بالمستخدم/tenant وعدم الثقة بالـ IDs القادمة من العميل | R-05/Authorization tests |
| [Multi-Tenant Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html) | Tenant context isolation، tenant-aware caching، data access boundaries | Tenant threat model |
| [CSRF Prevention Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html) | Custom request headers، origin checks، SameSite limitations، safe methods | R-05 |
| [Session Management Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) | Session entropy، lifecycle، rotation، invalidation، safe cookie handling | Session tests |
| [Multifactor Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Multifactor_Authentication_Cheat_Sheet.html) | MFA lifecycle، recovery، secure factor changes | R-06 |
| [Passkeys Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Passkeys_Security_Cheat_Sheet.html) | WebAuthn/Passkey deployment and phishing resistance | R-06 |
| [Logging Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html) | Event selection، sanitization، secret exclusion، log access/retention | R-09 |
| [Key Management Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Key_Management_Cheat_Sheet.html) | Key custody، access control، rotation، backup، recovery and compromise handling | R-01/R-02 |
| [Secrets Management Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html) | Secret lifecycle، access scopes، rotation، environment separation | R-01/R-02/R-11 |

## 6. NIST — Identity and Secure Development

| المرجع | سبب اعتماده | الاستخدام |
|---|---|---|
| [NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html) | أحدث إرشادات NIST للمصادقة وإدارة Authenticators | سياسة MFA، WebAuthn، recovery، authenticator lifecycle |
| [NIST SP 800-218 SSDF v1.1](https://csrc.nist.gov/pubs/sp/800/218/final) | إطار Secure Software Development Lifecycle | PR checks، dependency controls، build integrity، vulnerability response |

**ملاحظة:** اختيار MFA factor وAAL (عند الحاجة) يجب أن يعتمد على مستوى المخاطر الفعلي وسياسة المنتج؛ لا نعلن NIST AAL compliance لمجرد تفعيل TOTP أو Passkeys.

## 7. Practitioner references — مراجع خبرة تطبيقية

نستخدم هذه المصادر لصياغة سيناريوهات اختبار وفهم طرق الاستغلال؛ ونظل نرجع إلى ASVS/Microsoft/NIST كمرجع قبول رسمي:

| المرجع | ما يضيفه | طريقة استخدامه |
|---|---|---|
| [PortSwigger Web Security Academy — Access Control](https://portswigger.net/web-security/access-control) | يوضح طرق تجاوز قيود الوصول وفرق vertical/horizontal privilege escalation | بناء اختبارات الدور والموارد عبر متاجر مختلفة |
| [PortSwigger — IDOR](https://portswigger.net/web-security/access-control/idor) | يشرح استبدال IDs والوصول إلى بيانات مستخدم/tenant آخر | إنشاء مصفوفة Customer A/B وMerchant A/B |
| [PortSwigger — Authentication vulnerabilities](https://portswigger.net/web-security/authentication) | يشرح credential attacks وlogic flaws وworkflow bypass | اختبار login/reset/confirmation/recovery/MFA |
| [PortSwigger Web Security Academy](https://portswigger.net/web-security) | بيئة تعليمية عملية ومواد اختبار ويب | يستخدم كمرجع تدريب للمراجع/المختبر، لا كبديل عن فحص RetailFlow |

## 8. GitHub Actions / CodeQL / Dependency Security

| المرجع الرسمي | الاستخدام | Finding |
|---|---|---|
| [Secure use of GitHub Actions](https://docs.github.com/en/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions) | Least privilege للـ GITHUB_TOKEN، SHA pinning، untrusted input، workflow hardening | R-08 |
| [CodeQL language support](https://docs.github.com/en/code-security/code-scanning/introduction-to-code-scanning/about-code-scanning-with-codeql) | دعم C# وJavaScript/TypeScript واللغات المدعومة | R-08 |
| [Dependency Review](https://docs.github.com/en/code-security/supply-chain-security/understanding-your-software-supply-chain/about-dependency-review) | مراجعة التبعيات المضافة في Pull Requests | R-08 |
| [GitHub Secret Protection](https://docs.github.com/en/code-security/secret-scanning/introduction/about-secret-scanning) | Secret scanning وpush protection settings | R-08 |
| [CycloneDX](https://cyclonedx.org/specification/overview/) | صيغة SBOM قابلة للتبادل للمكونات والتبعيات | R-08 |

**سياسة قبول:** وجود Action في YAML ليس دليلاً على أن GitHub Branch Protection يشترط نجاحها أو أن Push Protection مفعّل. نرفق دليل إعدادات المستودع/Required Checks مع دليل CI run منفصل.

## 9. الخصوصية — الأردن

- [قانون حماية البيانات الشخصية الأردني رقم 24 لسنة 2023 — الترجمة الرسمية](https://www.modee.gov.jo/ebv4.0/root_storage/en/eb_list_page/official_translation_of_the_personal_data_protection_law_no.24_of_2023_-_stamped-2.pdf)
- [وزارة الاقتصاد الرقمي والريادة الأردنية](https://www.modee.gov.jo/)

**طريقة الاستخدام:** المرجع القانوني يوجه مراجعة Data Inventory، أغراض المعالجة، جهات المعالجة، الاحتفاظ، النقل عبر الحدود، إجراءات حقوق أصحاب البيانات، وحوادث البيانات. يجب أن يتحقق مستشار قانوني مؤهل من نص القانون واللوائح/التعليمات النافذة وأي تعديلات أو قرارات لاحقة قبل اعتماد مدد أو التزامات قانونية. هذه الوثيقة ليست رأيًا قانونيًا ولا تعلن امتثال RetailFlow للقانون.

## 10. سجل ربط المصادر بقرارات الإصلاح

| Finding / WP | المراجع الأساسية | سبب الاختيار |
|---|---|---|
| R-01 / SEC-WP-01 | ASVS V11/V14، Microsoft Data Protection Key Management، OWASP Key Management | حماية مفتاح التشفير والتعافي من فقدانه |
| R-02 / SEC-WP-02 | ASVS V12/V14، Microsoft SQL Security/TLS/TDE/Audit/Backup، CIS Benchmark | تقليل صلاحيات قاعدة البيانات وحماية الاتصال والنسخ |
| R-03 / SEC-WP-03 | OWASP API4، Microsoft Rate Limiting، OWASP Logging | إثبات الحصص عبر Instances ومراقبة إساءة الاستخدام |
| R-04 / SEC-WP-03 | ASVS V14، Microsoft Forwarded Headers | توثيق مصدر IP وحد الثقة للبروكسي |
| R-05 / SEC-WP-04 | ASVS V3، WSTG CSRF، Microsoft Anti-forgery، OWASP CSRF | إثبات المتصفحات والطلبات anonymous/authenticated |
| R-06 / SEC-WP-04 | ASVS V6، NIST 800-63B-4، OWASP MFA/Passkeys، Microsoft Authorization | حماية حسابات الإدارة والاسترداد ومقاومة التصيد |
| R-07 / SEC-WP-05 | WSTG، Playwright docs، OWASP ZAP | إثبات سلوك المتصفح وProduct Host |
| R-08 / SEC-WP-06 | NIST SSDF، GitHub Actions Security، CodeQL، CycloneDX | حماية سلسلة التوريد للـ .NET وFrontend |
| R-09 / SEC-WP-07 | ASVS V16، OWASP Logging، NIST SSDF | كشف الهجمات والتحقيق الآمن والاستجابة |
| R-10 / SEC-WP-08 | OWASP API4، Microsoft Rate Limiting/EF Concurrency | اختبار توفر الموارد وسلامة العمليات تحت الحمل |
| R-11 / SEC-WP-07 | ASVS V6، OWASP Forgot Password/Email Verification guidance، Microsoft App Secrets | حماية عمليات الاستعادة والتسليم |
| R-12 / SEC-WP-07 | Jordan PDPL No. 24 of 2023، ASVS V8 | حوكمة البيانات الشخصية والمعالجين والاحتفاظ |
| R-13 / SEC-WP-10 | OpenAPI 3.1، Microsoft ASP.NET Core OpenAPI، OWASP API9 | دقة API inventory والعقد المنشور |
| R-14 / SEC-WP-09 | ASVS governance + NIST SSDF | منع الانحراف بين الكود وسجل الأدلة |

## 11. قواعد تحديث هذا السجل

1. لا نضيف مرجعًا إلى جدول "معتمد" إلا بعد التأكد من الجهة والإصدار والحالة والرابط.
2. إذا تغير إصدار .NET أو SQL Server، راجع روابط Microsoft المطابقة قبل تبني توصية جديدة.
3. إذا تعارض blog أو فيديو مع معيار OWASP/Microsoft/NIST أو سلوك تجريبي على الإصدار المستهدف، لا نعتمد blog كقرار.
4. لا نسجل finding على أنه vulnerability إلا مع دليل استغلال قابل لإعادة الإنتاج أو مسار كود واضح يثبت انتهاك المتطلب.
5. لا نغلق finding استنادًا إلى أسماء اختبارات فقط؛ نراجع assertion، test environment، exact commit، وقيود الاختبار.
6. لا تُنشر أسرار، Cookies، PII، reset links، أو recovery codes ضمن evidence artifacts.

## 12. Change log

| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-09 | Initial source register mapped to current-main remediation plan. |
