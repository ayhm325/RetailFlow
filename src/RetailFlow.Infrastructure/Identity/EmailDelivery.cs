using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;

namespace RetailFlow.Infrastructure.Identity;

public sealed class EmailSettings
{
    /// <summary>
    /// Selects the delivery transport. Smtp remains the default for backwards compatibility.
    /// Use Brevo to send transactional messages through Brevo's HTTPS API.
    /// </summary>
    public string Provider { get; set; } = "Smtp";

    // Portal-specific origins prevent invitation/recovery links from crossing security boundaries.
    public string PlatformPortalBaseUrl { get; set; } = string.Empty;
    public string CompanyPortalBaseUrl { get; set; } = string.Empty;
    public string MerchantPortalBaseUrl { get; set; } = string.Empty;
    public string StorefrontPortalBaseUrl { get; set; } = string.Empty;

    // Legacy single origin retained only for Development fallback during migration.
    public string PublicBaseUrl { get; set; } = string.Empty;

    public string SmtpHost { get; set; } = string.Empty;

    public int SmtpPort { get; set; } = 587;

    public bool EnableSsl { get; set; } = true;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string? BrevoApiKey { get; set; }

    public string FromName { get; set; } = "RetailFlow";

    public string FromAddress { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 15;

    public string BrevoBaseUrl { get; set; } = "https://api.brevo.com/v3/";

    public string BrevoSenderName { get; set; } = "RetailFlow";

    public string? BrevoWebhookSecret { get; set; }

    /// <summary>
    /// Defaults to true so Production fails closed when the selected email transport or HTTPS PublicBaseUrl is not configured.
    /// </summary>
    public bool RequireConfiguredInProduction { get; set; } = true;
}

internal sealed class EmailSettingsValidator(
    bool isDevelopment) : IValidateOptions<EmailSettings>
{
    public ValidateOptionsResult Validate(string? name, EmailSettings settings)
    {
        var provider = string.IsNullOrWhiteSpace(settings.Provider) ? "Smtp" : settings.Provider.Trim();
        var useBrevo = string.Equals(provider, "Brevo", StringComparison.OrdinalIgnoreCase);
        var useSmtp = string.Equals(provider, "Smtp", StringComparison.OrdinalIgnoreCase);
        if (!useBrevo && !useSmtp)
        {
            return ValidateOptionsResult.Fail("Email:Provider must be either 'Smtp' or 'Brevo'.");
        }

        if (settings.SmtpPort is < 1 or > 65535)
        {
            return ValidateOptionsResult.Fail("Email:SmtpPort must be between 1 and 65535.");
        }

        if (settings.TimeoutSeconds is < 1 or > 120)
        {
            return ValidateOptionsResult.Fail("Email:TimeoutSeconds must be between 1 and 120.");
        }

        if (!string.IsNullOrWhiteSpace(settings.PublicBaseUrl))
        {
            if (!TryValidatePublicBaseUrl(settings.PublicBaseUrl, requireHttps: !isDevelopment, out var urlError))
            {
                return ValidateOptionsResult.Fail(urlError!);
            }
        }

        if (!isDevelopment && settings.RequireConfiguredInProduction)
        {
            if (string.IsNullOrWhiteSpace(settings.FromAddress) ||
                !MailAddress.TryCreate(settings.FromAddress.Trim(), out _))
            {
                return ValidateOptionsResult.Fail(
                    "A valid Email:FromAddress is required in Production when Email:RequireConfiguredInProduction is enabled.");
            }

            if (useSmtp)
            {
                if (string.IsNullOrWhiteSpace(settings.SmtpHost))
                {
                    return ValidateOptionsResult.Fail(
                        "Email:SmtpHost is required in Production when Email:Provider is Smtp.");
                }

                if (!settings.EnableSsl)
                {
                    return ValidateOptionsResult.Fail(
                        "Email:EnableSsl must be true in Production to enforce verified TLS/STARTTLS.");
                }

                var hasUser = !string.IsNullOrWhiteSpace(settings.Username);
                var hasPass = !string.IsNullOrWhiteSpace(settings.Password);
                if (hasUser != hasPass)
                {
                    return ValidateOptionsResult.Fail(
                        "Email:Username and Email:Password must both be provided when SMTP authentication is configured.");
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(settings.BrevoApiKey))
                {
                    return ValidateOptionsResult.Fail(
                        "Email:BrevoApiKey is required in Production when Email:Provider is Brevo.");
                }

                if (!TryValidatePublicBaseUrl(settings.BrevoBaseUrl, requireHttps: true, out var brevoUrlError))
                {
                    return ValidateOptionsResult.Fail(
                        brevoUrlError ?? "Email:BrevoBaseUrl must be a valid HTTPS URL in Production.");
                }
            }

            var portalBaseUrls = new Dictionary<string, string>
            {
                ["Email:PlatformPortalBaseUrl"] = settings.PlatformPortalBaseUrl,
                ["Email:CompanyPortalBaseUrl"] = settings.CompanyPortalBaseUrl,
                ["Email:MerchantPortalBaseUrl"] = settings.MerchantPortalBaseUrl,
                ["Email:StorefrontPortalBaseUrl"] = settings.StorefrontPortalBaseUrl
            };

            foreach (var (settingName, portalBaseUrl) in portalBaseUrls)
            {
                if (string.IsNullOrWhiteSpace(portalBaseUrl))
                {
                    return ValidateOptionsResult.Fail($"{settingName} is required in Production.");
                }

                if (!TryValidatePublicBaseUrl(portalBaseUrl, requireHttps: true, out var portalUrlError))
                {
                    return ValidateOptionsResult.Fail(
                        portalUrlError ?? $"{settingName} must be a valid HTTPS URL in Production.");
                }

                if (!IsOriginOnlyUrl(portalBaseUrl))
                {
                    return ValidateOptionsResult.Fail(
                        $"{settingName} must be an HTTPS origin without path, query, fragment, or credentials in Production.");
                }
            }
        }

        return ValidateOptionsResult.Success;
    }

    private static bool IsOriginOnlyUrl(string value)
    {
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) &&
               uri.AbsolutePath == "/" &&
               string.IsNullOrEmpty(uri.Query) &&
               string.IsNullOrEmpty(uri.Fragment) &&
               string.IsNullOrEmpty(uri.UserInfo);
    }

    internal static bool TryValidatePublicBaseUrl(string value, bool requireHttps, out string? error)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            error = "Email:PublicBaseUrl must be an absolute URI.";
            return false;
        }

        if (requireHttps)
        {
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                error = "Email:PublicBaseUrl must use the HTTPS scheme in Production.";
                return false;
            }
        }
        else if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            error = "Email:PublicBaseUrl must use HTTP or HTTPS.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "Email:PublicBaseUrl must not contain embedded credentials, query strings, or fragments.";
            return false;
        }

        error = null;
        return true;
    }
}

internal sealed class SmtpEmailSender : IRetailFlowEmailSender
{
    private readonly EmailSettings _settings;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<SmtpEmailSender> _logger;
    private readonly IEmailTemplateRenderer _templateRenderer;

    public SmtpEmailSender(
        IOptions<EmailSettings> settings,
        IHostEnvironment environment,
        ILogger<SmtpEmailSender> logger,
        IEmailTemplateRenderer? templateRenderer = null)
    {
        _settings = settings.Value;
        _environment = environment;
        _logger = logger;
        _templateRenderer = templateRenderer ?? BilingualEmailTemplateRenderer.Default;
    }

    public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderPasswordReset(resetLink),
            "PasswordReset",
            cancellationToken);

    public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderEmailConfirmation(confirmationLink),
            "EmailConfirmation",
            cancellationToken);

    public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderSecurityNotification(subject, message),
            "SecurityNotification",
            cancellationToken);

    public Task SendMerchantInvitationAsync(
        string toEmail,
        string storeName,
        string invitationLink,
        CancellationToken cancellationToken) =>
        SendMerchantInvitationAsync(
            toEmail,
            storeName,
            invitationLink,
            MerchantInvitationEmailKind.StoreManager,
            Guid.NewGuid(),
            cancellationToken);

    public Task SendMerchantInvitationAsync(
        string toEmail,
        string targetName,
        string invitationLink,
        MerchantInvitationEmailKind kind,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderMerchantInvitation(kind, targetName, invitationLink),
            "MerchantInvitation",
            cancellationToken);

    internal static MailMessage BuildMailMessage(string fromAddress, string toEmail, EmailContent content)
    {
        var message = new MailMessage(fromAddress, toEmail)
        {
            Subject = content.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = content.TextBody,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };

        var plainView = AlternateView.CreateAlternateViewFromString(
            content.TextBody,
            Encoding.UTF8,
            MediaTypeNames.Text.Plain);
        var htmlView = AlternateView.CreateAlternateViewFromString(
            content.HtmlBody,
            Encoding.UTF8,
            MediaTypeNames.Text.Html);

        message.AlternateViews.Add(plainView);
        message.AlternateViews.Add(htmlView);
        return message;
    }

    private async Task SendAsync(
        string toEmail,
        EmailContent content,
        string category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(_settings.SmtpHost) || string.IsNullOrWhiteSpace(_settings.FromAddress))
        {
            if (_environment.IsDevelopment())
            {
                _logger.LogInformation(
                    "Email delivery skipped in Development because SMTP settings are not configured. Category={Category}",
                    category);
                return;
            }

            _logger.LogError(
                "Email delivery failed because SMTP settings are missing or disabled in {Environment}. Category={Category}",
                _environment.EnvironmentName,
                category);
            throw new InvalidOperationException(
                "Email delivery is not configured for this environment.");
        }

        if (!_environment.IsDevelopment() && !_settings.EnableSsl)
        {
            throw new InvalidOperationException(
                "SMTP TLS (Email:EnableSsl=true) is required outside Development.");
        }

        using var message = BuildMailMessage(_settings.FromAddress, toEmail, content);

        var timeoutSeconds = Math.Clamp(_settings.TimeoutSeconds, 1, 120);
        using var client = new SmtpClient(_settings.SmtpHost, _settings.SmtpPort)
        {
            EnableSsl = _settings.EnableSsl,
            Timeout = timeoutSeconds * 1000
        };

        if (!string.IsNullOrWhiteSpace(_settings.Username))
        {
            client.Credentials = new NetworkCredential(_settings.Username, _settings.Password);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            await client.SendMailAsync(message, timeoutCts.Token);
            _logger.LogInformation("Audit: Security email accepted by SMTP server. Category={Category}", category);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogError(ex, "SMTP delivery timed out after {TimeoutSeconds}s. Category={Category}", timeoutSeconds, category);
            throw new TimeoutException($"SMTP delivery timed out after {timeoutSeconds} seconds.", ex);
        }
        catch (SmtpException ex)
        {
            _logger.LogError(ex, "SMTP delivery failed with StatusCode={StatusCode}. Category={Category}", ex.StatusCode, category);
            throw new InvalidOperationException("SMTP delivery failed.", ex);
        }
    }
}
