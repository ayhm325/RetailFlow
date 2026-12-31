using System.Net;
using System.Text;

using RetailFlow.Application.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Renders professional bilingual (Arabic RTL first, English LTR second) HTML and plain-text
/// transactional emails using table-based inline CSS compatible with Gmail, Outlook, and mobile clients.
/// </summary>
internal sealed class BilingualEmailTemplateRenderer : IEmailTemplateRenderer
{
    public static BilingualEmailTemplateRenderer Default { get; } = new();

    private const string BrandName = "RetailFlow";
    private const string BrandDark = "#0F172A";
    private const string BrandAccent = "#2563EB";
    private const string SurfaceBg = "#F1F5F9";
    private const string CardBg = "#FFFFFF";
    private const string BorderColor = "#E2E8F0";
    private const string TextPrimary = "#0F172A";
    private const string TextSecondary = "#475569";
    private const string TextMuted = "#64748B";
    private const string FontStack = "Segoe UI, Tahoma, Arial, Helvetica, sans-serif";

    public EmailContent RenderEmailConfirmation(string confirmationLink)
    {
        var safeUrl = ValidateActionUrl(confirmationLink, nameof(confirmationLink));

        var subject = "تأكيد البريد الإلكتروني — RetailFlow Email Confirmation";

        var html = BuildActionEmailHtml(
            eyebrow: "ACCOUNT VERIFICATION • تأكيد الحساب",
            arTitle: "أهلاً بك في RetailFlow!",
            arBody: "شكراً لإنشاء حسابك. بقيت خطوة واحدة لتفعيل حسابك والبدء باستخدام المنصة.",
            arButtonText: "تأكيد البريد الإلكتروني",
            arNote: "اضغط الزر أعلاه لفتح صفحة التأكيد وإتمام تفعيل بريدك الإلكتروني.",
            arFallbackLabel: "إذا لم يعمل الزر، يمكنك استخدام رابط التأكيد البديل التالي:",
            enTitle: "Welcome to RetailFlow!",
            enBody: "Thank you for creating your account. One step remains to verify your email and start using the platform.",
            enButtonText: "Confirm Email Address",
            enNote: "Click the button above to open the confirmation page and complete verifying your email address.",
            enFallbackLabel: "If the button does not work, use the fallback verification link below:",
            actionUrl: safeUrl);

        var text = BuildActionEmailText(
            arTitle: "أهلاً بك في RetailFlow!",
            arBody: "شكراً لإنشاء حسابك. بقيت خطوة واحدة لتفعيل حسابك والبدء باستخدام المنصة. افتح الرابط التالي ثم اضغط زر تأكيد البريد الإلكتروني:",
            enTitle: "Welcome to RetailFlow!",
            enBody: "Thank you for creating your account. One step remains to verify your email and start using the platform. Open the link below and click Confirm Email Address:",
            actionUrl: safeUrl);

        return new EmailContent(subject, html, text);
    }

    public EmailContent RenderPasswordReset(string resetLink)
    {
        var safeUrl = ValidateActionUrl(resetLink, nameof(resetLink));

        var subject = "إعادة تعيين كلمة المرور — RetailFlow Password Reset";

        var html = BuildActionEmailHtml(
            eyebrow: "PASSWORD RESET • إعادة تعيين كلمة المرور",
            arTitle: "طلب إعادة تعيين كلمة المرور",
            arBody: "تلقّينا طلباً لإعادة تعيين كلمة المرور الخاصة بحسابك في RetailFlow. إذا لم تكن أنت من طلب ذلك، يمكنك تجاهل هذه الرسالة بأمان.",
            arButtonText: "إعادة تعيين كلمة المرور",
            arNote: "سيفتح الزر صفحة إعادة تعيين كلمة المرور لإدخال كلمة مرور جديدة.",
            arFallbackLabel: "إذا لم يعمل الزر، يمكنك استخدام الرابط البديل التالي:",
            enTitle: "Password Reset Request",
            enBody: "We received a request to reset your RetailFlow account password. If you did not request this, you can safely ignore this email.",
            enButtonText: "Reset Password",
            enNote: "The button will open the password reset page so you can choose a new password.",
            enFallbackLabel: "If the button does not work, use the fallback link below:",
            actionUrl: safeUrl);

        var text = BuildActionEmailText(
            arTitle: "طلب إعادة تعيين كلمة المرور",
            arBody: "تلقّينا طلباً لإعادة تعيين كلمة المرور الخاصة بحسابك في RetailFlow. افتح الرابط التالي لإعادة تعيين كلمة المرور (وإذا لم تطلب ذلك يمكنك تجاهل الرسالة):",
            enTitle: "Password Reset Request",
            enBody: "We received a request to reset your RetailFlow account password. Open the link below to reset your password (if you did not request this, you can safely ignore this email):",
            actionUrl: safeUrl);

        return new EmailContent(subject, html, text);
    }

    public EmailContent RenderMerchantInvitation(
        MerchantInvitationEmailKind kind,
        string targetName,
        string invitationLink)
    {
        var safeUrl = ValidateActionUrl(invitationLink, nameof(invitationLink));
        var cleanTarget = string.IsNullOrWhiteSpace(targetName) ? BrandName : targetName.Trim();

        return kind switch
        {
            MerchantInvitationEmailKind.FoundingOwner => RenderFoundingOwnerInvitation(cleanTarget, safeUrl),
            MerchantInvitationEmailKind.StoreStaff => RenderStoreStaffInvitation(cleanTarget, safeUrl),
            _ => RenderStoreManagerInvitation(cleanTarget, safeUrl)
        };
    }

    private static EmailContent RenderFoundingOwnerInvitation(string accountName, string safeUrl)
    {
        var subject = $"دعوة تأسيس ملكية الشركة — {accountName} | RetailFlow Founding Owner Invitation";

        var html = BuildActionEmailHtml(
            eyebrow: "FOUNDING OWNER INVITATION • دعوة المالك المؤسس",
            arTitle: $"دعوة لتأسيس ملكية «{accountName}»",
            arBody: $"تمت دعوتك بصفتك المالك المؤسس لحساب الشركة «{accountName}» على منصة RetailFlow. أكمل قبول الدعوة لإعداد كلمة المرور وتفعيل الحساب.",
            arButtonText: "قبول دعوة تأسيس الحساب",
            arNote: "إذا لم تكن تتوقع هذه الدعوة، يمكنك تجاهل هذه الرسالة بأمان.",
            arFallbackLabel: "إذا لم يعمل الزر، يمكنك استخدام رابط الدعوة البديل التالي:",
            enTitle: $"Founding Owner Invitation for \"{accountName}\"",
            enBody: $"You have been invited as the Founding Owner of the merchant account \"{accountName}\" on RetailFlow. Accept the invitation to set your password and activate the account.",
            enButtonText: "Accept Founding Owner Invitation",
            enNote: "If you did not expect this invitation, you can safely ignore this email.",
            enFallbackLabel: "If the button does not work, use the fallback invitation link below:",
            actionUrl: safeUrl);

        var text = BuildActionEmailText(
            arTitle: $"دعوة لتأسيس ملكية «{accountName}»",
            arBody: $"تمت دعوتك بصفتك المالك المؤسس لحساب الشركة «{accountName}» على RetailFlow. افتح الرابط التالي لقبول الدعوة وإعداد كلمة المرور (وإذا لم تكن تتوقع هذه الدعوة يمكنك تجاهل الرسالة):",
            enTitle: $"Founding Owner Invitation for \"{accountName}\"",
            enBody: $"You have been invited as the Founding Owner of \"{accountName}\" on RetailFlow. Open the link below to accept your invitation and set your password (if you did not expect this, you can safely ignore this email):",
            actionUrl: safeUrl);

        return new EmailContent(subject, html, text);
    }

    private static EmailContent RenderStoreManagerInvitation(string storeName, string safeUrl)
    {
        var subject = $"دعوة إدارة المتجر — {storeName} | RetailFlow Store Manager Invitation";

        var html = BuildActionEmailHtml(
            eyebrow: "STORE MANAGER INVITATION • دعوة مدير متجر",
            arTitle: $"دعوة لإدارة متجر «{storeName}»",
            arBody: $"تمت دعوتك للانضمام بصفة مدير متجر لإدارة «{storeName}» على منصة RetailFlow. أكمل قبول الدعوة لإعداد كلمة المرور الخاصة بك.",
            arButtonText: "قبول دعوة إدارة المتجر",
            arNote: "إذا لم تكن تتوقع هذه الدعوة، يمكنك تجاهل هذه الرسالة بأمان.",
            arFallbackLabel: "إذا لم يعمل الزر، يمكنك استخدام رابط الدعوة البديل التالي:",
            enTitle: $"Store Manager Invitation for \"{storeName}\"",
            enBody: $"You have been invited as a Store Manager to manage \"{storeName}\" on RetailFlow. Accept the invitation to set your password and get started.",
            enButtonText: "Accept Store Manager Invitation",
            enNote: "If you did not expect this invitation, you can safely ignore this email.",
            enFallbackLabel: "If the button does not work, use the fallback invitation link below:",
            actionUrl: safeUrl);

        var text = BuildActionEmailText(
            arTitle: $"دعوة لإدارة متجر «{storeName}»",
            arBody: $"تمت دعوتك بصفة مدير متجر لإدارة «{storeName}» على RetailFlow. افتح الرابط التالي لقبول الدعوة وإعداد كلمة المرور (وإذا لم تكن تتوقع هذه الدعوة يمكنك تجاهل الرسالة):",
            enTitle: $"Store Manager Invitation for \"{storeName}\"",
            enBody: $"You have been invited as a Store Manager to manage \"{storeName}\" on RetailFlow. Open the link below to accept your invitation and set your password (if you did not expect this, you can safely ignore this email):",
            actionUrl: safeUrl);

        return new EmailContent(subject, html, text);
    }

    private static EmailContent RenderStoreStaffInvitation(string storeName, string safeUrl)
    {
        var subject = $"دعوة الانضمام كموظف متجر — {storeName} | RetailFlow Store Staff Invitation";

        var html = BuildActionEmailHtml(
            eyebrow: "STORE STAFF INVITATION • دعوة موظف متجر",
            arTitle: $"دعوة للانضمام إلى فريق متجر «{storeName}»",
            arBody: $"تمت دعوتك للانضمام بصفة موظف إدارة في متجر «{storeName}» على منصة RetailFlow. أكمل قبول الدعوة لإنشاء حساب موظف مستقل وإعداد كلمة المرور الخاصة بك.",
            arButtonText: "قبول دعوة الانضمام للفريق",
            arNote: "إذا لم تكن تتوقع هذه الدعوة، يمكنك تجاهل هذه الرسالة بأمان.",
            arFallbackLabel: "إذا لم يعمل الزر، يمكنك استخدام رابط الدعوة البديل التالي:",
            enTitle: $"Store Staff Invitation for \"{storeName}\"",
            enBody: $"You have been invited as a Store Staff member for \"{storeName}\" on RetailFlow. Accept the invitation to create your dedicated staff account and set your password.",
            enButtonText: "Accept Store Staff Invitation",
            enNote: "If you did not expect this invitation, you can safely ignore this email.",
            enFallbackLabel: "If the button does not work, use the fallback invitation link below:",
            actionUrl: safeUrl);

        var text = BuildActionEmailText(
            arTitle: $"دعوة للانضمام إلى فريق متجر «{storeName}»",
            arBody: $"تمت دعوتك بصفة موظف إدارة في متجر «{storeName}» على RetailFlow. افتح الرابط التالي لقبول الدعوة وإعداد كلمة المرور:",
            enTitle: $"Store Staff Invitation for \"{storeName}\"",
            enBody: $"You have been invited as a Store Staff member for \"{storeName}\" on RetailFlow. Open the link below to accept your invitation and set your password:",
            actionUrl: safeUrl);

        return new EmailContent(subject, html, text);
    }

    public EmailContent RenderSecurityNotification(string subject, string message)
    {
        var cleanSubject = string.IsNullOrWhiteSpace(subject)
            ? "RetailFlow Security Notification"
            : subject.Trim();
        var cleanMessage = string.IsNullOrWhiteSpace(message)
            ? "A security-related event occurred on your RetailFlow account."
            : message.Trim();

        var encodedSubject = Enc(cleanSubject);
        var encodedMessage = Enc(cleanMessage).Replace("\r\n", "<br/>").Replace("\n", "<br/>");

        var html = BuildDocumentShell(
            eyebrow: "SECURITY NOTIFICATION • إشعار أمني",
            innerRows: $"""
                <tr>
                  <td dir="rtl" align="right" style="padding:28px 32px 20px 32px;font-family:{FontStack};text-align:right;">
                    <h2 style="margin:0 0 12px 0;font-size:20px;line-height:1.4;color:{TextPrimary};font-weight:700;">إشعار أمني لحسابك</h2>
                    <p style="margin:0 0 12px 0;font-size:15px;line-height:1.7;color:{TextSecondary};">تم تسجيل إجراء أمني مهم على حسابك في {BrandName}. يرجى مراجعة التفاصيل أدناه.</p>
                    <div style="margin:16px 0 0 0;padding:14px 16px;background-color:#F8FAFC;border:1px solid {BorderColor};border-radius:8px;font-size:14px;line-height:1.6;color:{TextPrimary};text-align:left;" dir="ltr">
                      <strong>{encodedSubject}</strong><br/>
                      <span style="color:{TextSecondary};">{encodedMessage}</span>
                    </div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:0 32px;">
                    <hr style="border:0;border-top:1px solid {BorderColor};margin:0;" />
                  </td>
                </tr>
                <tr>
                  <td dir="ltr" align="left" style="padding:20px 32px 28px 32px;font-family:{FontStack};text-align:left;">
                    <h2 style="margin:0 0 10px 0;font-size:18px;line-height:1.4;color:{TextPrimary};font-weight:700;">Security Notice for Your Account</h2>
                    <p style="margin:0 0 8px 0;font-size:14px;line-height:1.65;color:{TextSecondary};">{encodedMessage}</p>
                    <p style="margin:12px 0 0 0;font-size:13px;line-height:1.6;color:{TextMuted};">If you did not perform this action, please secure your account and contact your administrator immediately.</p>
                  </td>
                </tr>
                """);

        var text = new StringBuilder()
            .AppendLine(BrandName)
            .AppendLine("================================")
            .AppendLine("إشعار أمني لحسابك في RetailFlow")
            .AppendLine("تم تسجيل إجراء أمني مهم على حسابك. التفاصيل:")
            .AppendLine()
            .AppendLine(cleanSubject)
            .AppendLine(cleanMessage)
            .AppendLine()
            .AppendLine("--------------------------------")
            .AppendLine("Security Notice for Your RetailFlow Account")
            .AppendLine(cleanMessage)
            .AppendLine()
            .AppendLine("هذه رسالة آلية من RetailFlow، يرجى عدم الرد عليها.")
            .AppendLine("This is an automated message from RetailFlow. Please do not reply.")
            .ToString();

        return new EmailContent(cleanSubject, html, text);
    }

    private static string BuildActionEmailHtml(
        string eyebrow,
        string arTitle,
        string arBody,
        string arButtonText,
        string arNote,
        string arFallbackLabel,
        string enTitle,
        string enBody,
        string enButtonText,
        string enNote,
        string enFallbackLabel,
        string actionUrl)
    {
        var encodedUrl = Enc(actionUrl);
        var arButton = BuildButtonHtml(encodedUrl, Enc(arButtonText), isRtl: true);
        var enButton = BuildButtonHtml(encodedUrl, Enc(enButtonText), isRtl: false);

        var innerRows = $"""
            <tr>
              <td dir="rtl" align="right" style="padding:28px 32px 24px 32px;font-family:{FontStack};text-align:right;">
                <h2 style="margin:0 0 12px 0;font-size:21px;line-height:1.4;color:{TextPrimary};font-weight:700;">{Enc(arTitle)}</h2>
                <p style="margin:0 0 20px 0;font-size:15px;line-height:1.75;color:{TextSecondary};">{Enc(arBody)}</p>
                {arButton}
                <p style="margin:16px 0 8px 0;font-size:13px;line-height:1.6;color:{TextMuted};">{Enc(arNote)}</p>
                <p style="margin:14px 0 4px 0;font-size:12px;line-height:1.6;color:{TextMuted};">{Enc(arFallbackLabel)}</p>
                <p dir="ltr" align="right" style="margin:0;font-size:12px;line-height:1.5;word-break:break-all;">
                  <a href="{encodedUrl}" style="color:{BrandAccent};text-decoration:underline;">{encodedUrl}</a>
                </p>
              </td>
            </tr>
            <tr>
              <td style="padding:0 32px;">
                <hr style="border:0;border-top:1px solid {BorderColor};margin:0;" />
              </td>
            </tr>
            <tr>
              <td dir="ltr" align="left" style="padding:24px 32px 28px 32px;font-family:{FontStack};text-align:left;">
                <h2 style="margin:0 0 10px 0;font-size:19px;line-height:1.4;color:{TextPrimary};font-weight:700;">{Enc(enTitle)}</h2>
                <p style="margin:0 0 18px 0;font-size:14px;line-height:1.65;color:{TextSecondary};">{Enc(enBody)}</p>
                {enButton}
                <p style="margin:16px 0 8px 0;font-size:13px;line-height:1.6;color:{TextMuted};">{Enc(enNote)}</p>
                <p style="margin:14px 0 4px 0;font-size:12px;line-height:1.6;color:{TextMuted};">{Enc(enFallbackLabel)}</p>
                <p style="margin:0;font-size:12px;line-height:1.5;word-break:break-all;">
                  <a href="{encodedUrl}" style="color:{BrandAccent};text-decoration:underline;">{encodedUrl}</a>
                </p>
              </td>
            </tr>
            """;

        return BuildDocumentShell(eyebrow, innerRows);
    }

    private static string BuildButtonHtml(string encodedUrl, string encodedText, bool isRtl)
    {
        var align = isRtl ? "right" : "left";
        return $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" align="{align}" style="margin:0;">
              <tr>
                <td align="center" bgcolor="{BrandAccent}" style="border-radius:8px;">
                  <a href="{encodedUrl}" target="_blank" rel="noopener noreferrer" style="display:inline-block;padding:13px 26px;font-family:{FontStack};font-size:14px;font-weight:700;color:#FFFFFF;text-decoration:none;border-radius:8px;background-color:{BrandAccent};border:1px solid {BrandAccent};">{encodedText}</a>
                </td>
              </tr>
            </table>
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%"><tr><td style="font-size:1px;line-height:1px;height:4px;">&nbsp;</td></tr></table>
            """;
    }

    private static string BuildDocumentShell(string eyebrow, string innerRows)
    {
        return $"""
            <!DOCTYPE html>
            <html lang="ar" xmlns="http://www.w3.org/1999/xhtml">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{BrandName}</title>
            </head>
            <body style="margin:0;padding:0;background-color:{SurfaceBg};font-family:{FontStack};color:{TextPrimary};">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:{SurfaceBg};padding:24px 12px;">
                <tr>
                  <td align="center">
                    <table role="presentation" width="600" cellpadding="0" cellspacing="0" border="0" style="width:100%;max-width:600px;background-color:{CardBg};border:1px solid {BorderColor};border-radius:12px;overflow:hidden;">
                      <tr>
                        <td style="background-color:{BrandDark};padding:24px 32px;text-align:center;font-family:{FontStack};">
                          <div style="font-size:24px;font-weight:800;letter-spacing:-0.02em;color:#FFFFFF;line-height:1.2;">{BrandName}</div>
                          <div style="margin-top:6px;font-size:11px;font-weight:600;letter-spacing:0.1em;color:#94A3B8;text-transform:uppercase;">{Enc(eyebrow)}</div>
                        </td>
                      </tr>
                      {innerRows}
                      <tr>
                        <td style="background-color:#F8FAFC;border-top:1px solid {BorderColor};padding:18px 32px;text-align:center;font-family:{FontStack};">
                          <p dir="rtl" style="margin:0 0 6px 0;font-size:12px;line-height:1.6;color:{TextMuted};">هذه رسالة آلية من {BrandName}، يرجى عدم الرد عليها.</p>
                          <p dir="ltr" style="margin:0;font-size:11px;line-height:1.5;color:{TextMuted};">This is an automated message from {BrandName}. Please do not reply.</p>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    private static string BuildActionEmailText(
        string arTitle,
        string arBody,
        string enTitle,
        string enBody,
        string actionUrl)
    {
        return new StringBuilder()
            .AppendLine(BrandName)
            .AppendLine("================================")
            .AppendLine(arTitle)
            .AppendLine(arBody)
            .AppendLine()
            .AppendLine(actionUrl)
            .AppendLine()
            .AppendLine("--------------------------------")
            .AppendLine(enTitle)
            .AppendLine(enBody)
            .AppendLine()
            .AppendLine(actionUrl)
            .AppendLine()
            .AppendLine("هذه رسالة آلية من RetailFlow، يرجى عدم الرد عليها.")
            .AppendLine("This is an automated message from RetailFlow. Please do not reply.")
            .ToString();
    }

    private static string ValidateActionUrl(string url, string paramName)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Transactional email action links must be absolute HTTP or HTTPS URLs.", paramName);
        }

        return uri.AbsoluteUri;
    }

    private static string Enc(string value) => WebUtility.HtmlEncode(value);
}
