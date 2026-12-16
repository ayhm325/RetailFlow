# إعداد Brevo لإرسال البريد المعاملاتي في RetailFlow

**الحالة:** تكامل Brevo موجود خلف `IRetailFlowEmailSender`؛ يحتاج تفعيل حساب Brevo وإعداد الأسرار والنطاق قبل إرسال بريد حقيقي.

## 1. تجهيز حساب Brevo

1. أنشئ حساباً في [Brevo](https://www.brevo.com/).
2. من إعدادات المرسلين والنطاقات، أضف نطاق الإرسال الذي تملكه.
3. أكمل توثيق النطاق باستخدام سجلات DNS التي يعرضها Brevo لحسابك. لا تنسخ سجلات SPF/DKIM من نطاق آخر ولا تخمّن قيمها.
4. أضف عنوان المرسل مثل `noreply@your-domain.com` وتأكد من أنه ظاهر كمرسل موثّق/مسموح به في حساب Brevo.
5. أنشئ API Key من إعدادات API Keys واحتفظ به كسر. لا ترسله في المحادثات ولا تضفه إلى Git.

> استخدم نطاقاً تملكه وتستطيع تعديل DNS الخاص به. توثيق SPF/DKIM، وإضافة DMARC بسياسة تدريجية، جزء من جاهزية التسليم الإنتاجي وليس بديلاً عن توثيق المرسل داخل Brevo.

## 2. إعداد Development عبر User Secrets

التطوير المحلي الافتراضي يبقى على SMTP/Mailpit. لا تحوّل Development إلى Brevo إلا عندما تريد تجربة الإرسال الحقيقي وكان رابط التطبيق قابلاً للوصول من جهاز استقبال البريد.

من جذر المستودع في PowerShell:

```powershell
dotnet user-secrets set "Email:Provider" "Brevo" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
dotnet user-secrets set "Email:BrevoApiKey" "<YOUR_BREVO_API_KEY>" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
dotnet user-secrets set "Email:FromAddress" "noreply@your-domain.com" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
dotnet user-secrets set "Email:FromName" "RetailFlow" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
dotnet user-secrets set "Email:PublicBaseUrl" "https://your-public-app-domain.com" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
```

لا تستخدم `localhost` كرابط تأكيد في رسالة سترسل إلى بريد حقيقي؛ المتلقي لن يستطيع عادةً الوصول إلى خدمة localhost الموجودة على جهاز المطوّر.

للعودة إلى Mailpit أو SMTP محلي:

```powershell
dotnet user-secrets set "Email:Provider" "Smtp" --project .\src\RetailFlow.Api\RetailFlow.Api.csproj
```

ثم اضبط `Email:SmtpHost` و`Email:SmtpPort` وبيانات SMTP المحلية حسب إعداد Mailpit لديك.

## 3. إعداد Production

أضف المفاتيح التالية إلى Secret Manager أو إعدادات البيئة السرية في منصة الاستضافة، وليس إلى `appsettings.json` أو Git:

| Environment variable | القيمة |
|---|---|
| `Email__Provider` | `Brevo` |
| `Email__BrevoApiKey` | مفتاح API الحقيقي من حساب Brevo |
| `Email__FromAddress` | عنوان المرسل الذي وثقته في Brevo |
| `Email__FromName` | `RetailFlow` |
| `Email__PublicBaseUrl` | عنوان HTTPS العام الذي يخدم واجهة RetailFlow |
| `Email__BrevoWebhookSecret` | سر التحقق (`Bearer Token`) لنقطة `POST /api/webhooks/email/brevo` |
| `Email__TimeoutSeconds` | `15` (اختياري؛ الافتراضي `15`) |

عند `Email:Provider=Brevo` لا تحتاج إلى `SmtpHost` أو `SmtpUsername` أو `SmtpPassword`. سيفشل التطبيق عند Startup خارج Development إذا غاب API Key أو عنوان المرسل أو رابط HTTPS العام، ما دام `Email:RequireConfiguredInProduction=true`.

## 4. اختبار المسار من RetailFlow

1. شغّل التطبيق بعد إضافة الإعدادات السرية.
2. أنشئ حساب عميل ببريد حقيقي تستطيع الوصول إليه.
3. راقب استجابة التسجيل غير الكاشفة؛ الرسالة تُضاف إلى `EmailOutbox` ولا يتم إرسالها مباشرة من طلب HTTP.
4. راقب سجلات العامل الخلفي وTransactional Logs داخل Brevo.
5. افتح رابط التأكيد من الرسالة، وتأكد من أن `EmailConfirmed` أصبح `true` وأن تسجيل الدخول أصبح ممكناً.
6. اختبر أيضاً إعادة إرسال التأكيد واستعادة كلمة المرور ودعوة التاجر.

حالة `Completed` في `EmailOutbox` تعني أن Brevo قبل طلب الإرسال بنجاح، ولا تعني وحدها أن الرسالة وصلت إلى Inbox. افحص سجلات Brevo وصندوق Spam عند اختبار التسليم.

## 5. معالجة الارتداد والشكاوى (`Webhook & Suppression`) وما بقي تشغيلياً

- **منفذ في الكود:** نقطة `POST /api/webhooks/email/brevo` (محمية بـ `Authorization: Bearer <Email:BrevoWebhookSecret>` ومقارنة ثابتة الزمن)، وجدول `dbo.EmailSuppressions` (بصمات `HMAC-SHA256` بلا PII خام)، وفحص `IEmailSuppressionStore` قبل الإرسال في `BrevoEmailSender` لأحداث `hard_bounce` و`spam` و`blocked` و`unsubscribed`.
- **متبقي تشغيلياً عند التفعيل الإنتاجي:**
  - تسجيل رابط الـ Webhook في لوحة Brevo مع تفعيل `Bearer Token` وحصر نطاقات IP (`1.179.112.0/20` و`172.246.240.0/20`) في WAF/Reverse Proxy.
  - لوحات مراقبة مستقلة لحصة Brevo وسمعة النطاق (`retailflow.email.delivery_failures`).
  - إعداد سجلات DNS (`SPF`, `DKIM`, `DMARC`) على النطاق الإنتاجي.

يبقى `EmailOutbox` هو المسؤول عن الجدولة وإعادة المحاولة وDead Letter. لا تضف إرسالاً مباشراً من Controllers أو Endpoints.

## مرجع المزود

- [Brevo — Send a transactional email](https://developers.brevo.com/docs/send-a-transactional-email)
- [Brevo — API reference](https://developers.brevo.com/reference/send-transac-email)
