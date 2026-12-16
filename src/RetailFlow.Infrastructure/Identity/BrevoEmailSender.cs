using System.Net.Http.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Brevo Transactional Email API v3 adapter (POST /v3/smtp/email) with durable suppression checks (D-06).
/// </summary>
internal sealed class BrevoEmailSender : IRetailFlowEmailSender
{
    private readonly HttpClient _httpClient;
    private readonly EmailSettings _settings;
    private readonly IEmailSuppressionStore _suppressionStore;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<BrevoEmailSender> _logger;

    public BrevoEmailSender(
        HttpClient httpClient,
        IOptions<EmailSettings> settings,
        IEmailSuppressionStore suppressionStore,
        IHostEnvironment environment,
        ILogger<BrevoEmailSender> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _suppressionStore = suppressionStore;
        _environment = environment;
        _logger = logger;
    }

    public Task SendPasswordResetAsync(string toEmail, string resetLink, CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            "RetailFlow Password Reset",
            $"A password reset was requested for your account. Open the following link to reset your password:\n\n{resetLink}\n\nIf you did not request this, you can safely ignore this email.",
            "password-reset",
            cancellationToken);

    public Task SendEmailConfirmationAsync(string toEmail, string confirmationLink, CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            "RetailFlow Email Confirmation",
            $"Please confirm your email address by opening the following link:\n\n{confirmationLink}",
            "email-confirmation",
            cancellationToken);

    public Task SendSecurityNotificationAsync(string toEmail, string subject, string message, CancellationToken cancellationToken) =>
        SendAsync(toEmail, subject, message, "security-notification", cancellationToken);

    public Task SendMerchantInvitationAsync(
        string toEmail,
        string storeName,
        string invitationLink,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            $"RetailFlow Merchant Invitation — {storeName}",
            $"You have been invited to manage '{storeName}' on RetailFlow. Open the following link to accept your invitation and set your password:\n\n{invitationLink}\n\nIf you did not expect this invitation, you can safely ignore this email.",
            "merchant-invitation",
            cancellationToken);

    private async Task SendAsync(
        string toEmail,
        string subject,
        string body,
        string category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(_settings.BrevoApiKey) || string.IsNullOrWhiteSpace(_settings.FromAddress))
        {
            if (_environment.IsDevelopment())
            {
                _logger.LogInformation(
                    "Brevo email delivery skipped in Development because BrevoApiKey or FromAddress is not configured. Category={Category}",
                    category);
                return;
            }

            throw new InvalidOperationException(
                "Brevo email transport is not configured for a non-Development environment.");
        }

        if (await _suppressionStore.IsSuppressedAsync(toEmail, cancellationToken))
        {
            _logger.LogWarning(
                "Audit: BrevoEmailDeliverySkippedSuppressed Category={Category}",
                category);
            return;
        }

        var payload = new BrevoSendEmailRequest(
            Sender: new BrevoEmailAddress(_settings.FromAddress.Trim(), string.IsNullOrWhiteSpace(_settings.BrevoSenderName) ? "RetailFlow" : _settings.BrevoSenderName.Trim()),
            To: [new BrevoEmailAddress(toEmail.Trim(), null)],
            Subject: subject,
            TextContent: body,
            Tags: [category]);

        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("api-key", _settings.BrevoApiKey.Trim());
        request.Headers.Add("accept", "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Brevo transactional email API returned HTTP {(int)response.StatusCode} for Category={category}.");
        }
    }

    private sealed record BrevoSendEmailRequest(
        [property: JsonPropertyName("sender")] BrevoEmailAddress Sender,
        [property: JsonPropertyName("to")] BrevoEmailAddress[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("textContent")] string TextContent,
        [property: JsonPropertyName("tags")] string[] Tags);

    private sealed record BrevoEmailAddress(
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("name")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Name);
}
