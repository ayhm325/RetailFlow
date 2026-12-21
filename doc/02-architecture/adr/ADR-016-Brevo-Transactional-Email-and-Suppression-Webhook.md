# ADR-016: تكامل Brevo للبريد المعاملاتي وآلية حجب الارتداد والشكاوى (`D-06`)

* **الحالة:** `Proposed` *(بانتظار اعتماد مالك المشروع النهائي لتهيئة الإنتاج والدومين)*
* **الرقم السابق:** `ADR-011` *(أُعيد ترقيمه في `2026-12-22` لفك التضارب مع `ADR-011-Electronics-Storefront-Template.md` المعتمد؛ ويكمّل [ADR-010](./ADR-010-Brevo-Transactional-Email-Provider.md) بإضافة Webhook الحظر وجدول `dbo.EmailSuppressions`)*
* **التاريخ:** `2026-12-16`
* **المراجع المرتبطة:** `D-06`, `D-08`, `R-11`, [ADR-009](./ADR-009-Durable-SQL-Email-Outbox.md), [ADR-008](./ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md)

## 1. السياق والمشكلة
يعتمد RetailFlow على `EmailOutbox` (`ADR-009`) لإرسال رسائل تأكيد البريد وإعادة تعيين كلمة المرور ودعوات التجار عبر `IRetailFlowEmailSender` (`SmtpEmailSender`). في بيئة الإنتاج (`D-06` / `R-11`)، يلزم دعم مزود بريد معاملاتي مُدار مع معالجة أحداث الارتداد والشكاوى (`hard_bounce`, `spam`, `blocked`, `unsubscribed`) ومنع إعادة الإرسال لعناوين محجوبة، مع الحفاظ على التوافق الكامل مع `SmtpEmailSender` وMailpit في التطوير المحلي.

## 2. القرار الهندسي المقترح
إضافة محوّل **Brevo Transactional Email API v3** (`BrevoEmailSender : IRetailFlowEmailSender`) بجانب `SmtpEmailSender` عبر الإعداد `Email:Provider` (القيمة الافتراضية `"Smtp"`، أو `"Brevo"`):
1. **الإرسال عبر API الرسمي:** `POST https://api.brevo.com/v3/smtp/email` مع ترويسة `api-key` وإرسال `textContent` وتصنيف `tags` (`email-confirmation`, `password-reset`, `merchant-invitation`, `security-notification`).
2. **حجب المستلمين المتين دون تخزين PII خام (`dbo.EmailSuppressions`):**
   - تخزين بصمة `HMAC-SHA256` (`RecipientKeyHash`, `binary(32)`) عبر `EmailCooldownFingerprintService` دون تخزين البريد الخام في جدول الحجب.
   - فحص `IEmailSuppressionStore.IsSuppressedAsync` قبل الإرسال عبر Brevo وتخطي الإرسال مع تسجيل تدقيق `Audit: BrevoEmailDeliverySkippedSuppressed`.
3. **نقطة Webhook محمية (`POST /api/webhooks/email/brevo`):**
   - فشل مغلق (`503`) عند غياب `Email:BrevoWebhookSecret`.
   - التحقق من `Authorization: Bearer <secret>` بمقارنة ثابتة الزمن (`CryptographicOperations.FixedTimeEquals`) وإرجاع `401` عند الفشل.
   - معالجة أحداث `hard_bounce`, `spam`, `blocked`, `unsubscribed` بشكل متكرر آمن (Idempotent) وزيادة مقياس `retailflow.email.delivery_failures`.
   - **عدم إخفاء أخطاء الاستمرارية:** تُعامل فقط مخالفة المفتاح الأساسي `PK_EmailSuppressions` الناتجة عن Webhook متزامن كحالة Idempotent؛ أي خطأ حفظ آخر يجب أن يفشل الطلب حتى لا يُرسل `200` قبل ضمان حفظ الحجب.
   - **تزامن إدراج الحجب:** عند اكتشاف إدراج متزامن، يُعاد تحميل السجل الفائز وتحديث بيانات الحدث؛ وإذا لم يظهر السجل بعد خطأ المفتاح الأساسي، يُعاد رمي الخطأ ولا يتم إقرار الحدث.

## 3. البدائل المدروسة
* **الاعتماد على SMTP فقط:** لا يوفر تتبعاً برمجياً للارتداد والشكاوى (`Bounce/Complaint Suppression`).
* **Postmark / AWS SES:** يوفران توقيع HMAC-SHA256 لكل Webhook، لكن Brevo يوفر طبقة مجانية مناسبة للـ MVP وخوادم أوروبية مع DPA مدمج وISO 27001.

## 4. العواقب وخطة التراجع
* **التراجع الفوري (Rollback):** ضبط `Email:Provider = "Smtp"` يعيد النظام فوراً إلى `SmtpEmailSender` دون تعديل كود أو فقدان رسائل `EmailOutbox`.
* **متطلبات الإنتاج المفتوحة:** تزويد `Email:BrevoApiKey` و`Email:BrevoWebhookSecret` في Secret Manager، حصر IP لـ Webhook في WAF/Reverse Proxy (`1.179.112.0/20`, `172.246.240.0/20`)، وإعداد دومين خاص مع `SPF` + `DKIM` + `DMARC`.

## 5. الأدلة والاختبارات والمصادر الرسمية
* **التوثيق الرسمي:** Brevo Transactional Email API (`POST /v3/smtp/email`) وBrevo Webhooks (`Bearer` auth + IP ranges) وMicrosoft Learn (`IHttpClientFactory`, `CryptographicOperations.FixedTimeEquals`).
* **الاختبارات المنفذة على SQL Server (`2026-12-16`):** `BrevoEmailIntegrationTests` + `F06EmailOutboxTests` + `D03D04EmailConfirmationAndEnumerationTests` (`27/27` Passed)، و`RetailFlow.Domain.UnitTests` (`72/72` Passed).
