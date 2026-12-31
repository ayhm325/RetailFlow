using System.Net.Mime;
using System.Text;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class BilingualEmailTemplateRendererTests
{
    private readonly IEmailTemplateRenderer _renderer = BilingualEmailTemplateRenderer.Default;

    [Fact]
    public void RenderEmailConfirmation_ProducesArabicFirstRtlAndEnglishSecondLtrWithButtonAndFallbackLink()
    {
        const string link = "https://shop.example.com/s/demo/confirm-email?userId=123&token=abc";
        var content = _renderer.RenderEmailConfirmation(link);

        Assert.Equal("تأكيد البريد الإلكتروني — RetailFlow Email Confirmation", content.Subject);
        Assert.Contains("dir=\"rtl\"", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("dir=\"ltr\"", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("تأكيد البريد الإلكتروني", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Confirm Email Address", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("href=\"https://shop.example.com/s/demo/confirm-email?userId=123&amp;token=abc\"", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(link, content.TextBody, StringComparison.Ordinal);

        var arIndex = content.HtmlBody.IndexOf("تأكيد البريد الإلكتروني", StringComparison.Ordinal);
        var enIndex = content.HtmlBody.IndexOf("Confirm Email Address", StringComparison.Ordinal);
        Assert.True(arIndex >= 0 && enIndex > arIndex, "Arabic section must appear before English section.");
    }

    [Fact]
    public void RenderPasswordReset_ProducesBilingualHtmlAndText()
    {
        const string link = "https://shop.example.com/s/demo/reset-password?email=a%40b.com&token=xyz";
        var content = _renderer.RenderPasswordReset(link);

        Assert.Contains("إعادة تعيين كلمة المرور", content.Subject, StringComparison.Ordinal);
        Assert.Contains("إعادة تعيين كلمة المرور", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Reset Password", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(link, content.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderMerchantInvitation_DistinguishesFoundingOwnerAndStoreManagerAndHtmlEncodesTargetName()
    {
        const string targetName = "Al-Noor <Trading> & Co.";
        const string link = "https://shop.example.com/accept-invitation#token=secret";

        var owner = _renderer.RenderMerchantInvitation(MerchantInvitationEmailKind.FoundingOwner, targetName, link);
        Assert.Contains("تأسيس ملكية", owner.Subject, StringComparison.Ordinal);
        Assert.Contains("Founding Owner", owner.Subject, StringComparison.Ordinal);
        Assert.Contains("قبول دعوة تأسيس الحساب", owner.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Accept Founding Owner Invitation", owner.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<Trading>", owner.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;Trading&gt;", owner.HtmlBody, StringComparison.Ordinal);

        var manager = _renderer.RenderMerchantInvitation(MerchantInvitationEmailKind.StoreManager, targetName, link);
        Assert.Contains("إدارة المتجر", manager.Subject, StringComparison.Ordinal);
        Assert.Contains("Store Manager", manager.Subject, StringComparison.Ordinal);
        Assert.Contains("قبول دعوة إدارة المتجر", manager.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Accept Store Manager Invitation", manager.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderSecurityNotification_HtmlEncodesMessageAndIncludesBilingualSections()
    {
        var content = _renderer.RenderSecurityNotification(
            "RetailFlow Password Changed",
            "Password reset <script>alert(1)</script>\nAll sessions revoked.");

        Assert.Equal("RetailFlow Password Changed", content.Subject);
        Assert.Contains("إشعار أمني", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Security Notice", content.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("All sessions revoked.", content.TextBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("not-a-url")]
    [InlineData("")]
    public void RenderEmailConfirmation_RejectsInvalidOrNonHttpActionUrl(string invalidUrl)
    {
        Assert.Throws<ArgumentException>(() => _renderer.RenderEmailConfirmation(invalidUrl));
    }

    [Fact]
    public void SmtpBuildMailMessage_IncludesPlainTextAndHtmlAlternateViews()
    {
        var content = _renderer.RenderEmailConfirmation("https://shop.example.com/confirm-email?token=smtp-test");
        using var message = SmtpEmailSender.BuildMailMessage("noreply@example.com", "user@example.com", content);

        Assert.Equal(content.Subject, message.Subject);
        Assert.Equal(Encoding.UTF8, message.SubjectEncoding);
        Assert.Equal(2, message.AlternateViews.Count);
        Assert.Contains(message.AlternateViews, v => v.ContentType.MediaType == MediaTypeNames.Text.Plain);
        Assert.Contains(message.AlternateViews, v => v.ContentType.MediaType == MediaTypeNames.Text.Html);
    }
}
