namespace RetailFlow.Application.Identity;

/// <summary>
/// Provider-independent rendered transactional email payload containing both HTML and plain-text bodies.
/// </summary>
public sealed record EmailContent(
    string Subject,
    string HtmlBody,
    string TextBody);

/// <summary>
/// Approved merchant invitation email template kinds.
/// </summary>
public enum MerchantInvitationEmailKind
{
    /// <summary>
    /// Store-scoped invitation for a StoreManager.
    /// </summary>
    StoreManager = 0,

    /// <summary>
    /// Account-scoped invitation for the Founding Owner of a merchant company account.
    /// </summary>
    FoundingOwner = 1,

    /// <summary>
    /// Store-scoped invitation for a StoreStaff team member issued by a StoreManager.
    /// </summary>
    StoreStaff = 2
}

/// <summary>
/// Renders transactional emails independently of the delivery transport (Brevo, SMTP, etc.).
/// </summary>
public interface IEmailTemplateRenderer
{
    EmailContent RenderEmailConfirmation(string confirmationLink);

    EmailContent RenderPasswordReset(string resetLink);

    EmailContent RenderMerchantInvitation(
        MerchantInvitationEmailKind kind,
        string targetName,
        string invitationLink);

    EmailContent RenderSecurityNotification(
        string subject,
        string message);
}
