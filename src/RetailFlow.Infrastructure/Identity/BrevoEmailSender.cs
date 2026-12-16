using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Sends transactional messages through Brevo's HTTPS API.
/// The API key is supplied from configuration and is never written to logs.
/// </summary>
internal sealed class BrevoEmailSender : IRetailFlowEmailSender
{
    public const string ApiBaseAddress = "https://api.brevo.com/v3/";

    private readonly HttpClient _httpClient;
    private readonly EmailSettings _settings;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<BrevoEmailSender> _logger;

    public BrevoEmailSender(
        HttpClient httpClient,
        IOptions<EmailSettings> settings,
        IHostEnvironment environment,
        ILogger<BrevoEmailSender> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _environment = environment;
        _logger = logger;
    }

    public Task SendPasswordResetAsync(
        string toEmail,
        string resetLink,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            "RetailFlow Password Reset",
            $"A password reset was requested for your account. Open the following link to reset your password:\n\n{resetLink}\n\nIf you did not request this, you can safely ignore this email.",
            "PasswordReset",
            cancellationToken);

    public Task SendEmailConfirmationAsync(
        string toEmail,
        string confirmationLink,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            "RetailFlow Email Confirmation",
            $"Please confirm your email address by opening the following link:\n\n{confirmationLink}",
            "EmailConfirmation",
            cancellationToken);

    public Task SendSecurityNotificationAsync(
        string toEmail,
        string subject,
        string message,
        CancellationToken cancellationToken) =>
        SendAsync(toEmail, subject, message, "SecurityNotification", cancellationToken);

    public Task SendMerchantInvitationAsync(
        string toEmail,
        string storeName,
        string invitationLink,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            $"RetailFlow Merchant Invitation — {storeName}",
            $"You have been invited to manage '{storeName}' on RetailFlow. Open the following link to accept your invitation and set your password:\n\n{invitationLink}\n\nIf you did not expect this invitation, you can safely ignore this email.",
            "MerchantInvitation",
            cancellationToken);

    private async Task SendAsync(
        string toEmail,
        string subject,
        string textContent,
        string category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(_settings.BrevoApiKey) ||
            string.IsNullOrWhiteSpace(_settings.FromAddress))
        {
            if (_environment.IsDevelopment())
            {
                _logger.LogInformation(
                    "Email delivery skipped in Development because Brevo credentials or sender settings are not configured. Category={Category}",
                    category);
                return;
            }

            _logger.LogError(
                "Email delivery failed because Brevo is not configured in {Environment}. Category={Category}",
                _environment.EnvironmentName,
                category);
            throw new InvalidOperationException("Brevo email delivery is not configured for this environment.");
        }

        if (!MailAddress.TryCreate(toEmail.Trim(), out _))
        {
            throw new FormatException("The transactional email recipient address is invalid.");
        }

        var timeoutSeconds = Math.Clamp(_settings.TimeoutSeconds, 1, 120);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var payload = new BrevoTransactionalEmailRequest(
            new BrevoSender(_settings.FromName, _settings.FromAddress),
            [new BrevoRecipient(toEmail.Trim())],
            subject,
            textContent,
            ["retailflow", category]);

        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email");
        request.Headers.TryAddWithoutValidation("api-key", _settings.BrevoApiKey);
        request.Headers.Accept.ParseAdd("application/json");
        request.Content = JsonContent.Create(payload);

        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"Brevo transactional email request failed with HTTP {(int)response.StatusCode} ({response.StatusCode}).",
                    inner: null,
                    response.StatusCode);
            }

            _logger.LogInformation(
                "Audit: Transactional email accepted by Brevo. Category={Category} HttpStatusCode={StatusCode}",
                category,
                (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogError(
                ex,
                "Brevo delivery timed out after {TimeoutSeconds}s. Category={Category}",
                timeoutSeconds,
                category);
            throw new TimeoutException($"Brevo delivery timed out after {timeoutSeconds} seconds.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                ex,
                "Brevo delivery request failed. HttpStatusCode={StatusCode} Category={Category}",
                ex.StatusCode is null ? null : (int)ex.StatusCode.Value,
                category);
            throw;
        }
    }

    private sealed record BrevoTransactionalEmailRequest(
        BrevoSender Sender,
        IReadOnlyList<BrevoRecipient> To,
        string Subject,
        string TextContent,
        IReadOnlyList<string> Tags);

    private sealed record BrevoSender(string Name, string Email);

    private sealed record BrevoRecipient(string Email);
}
