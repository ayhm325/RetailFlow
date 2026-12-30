using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;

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
    private readonly IEmailSuppressionStore? _suppressionStore;
    private readonly IEmailTemplateRenderer _templateRenderer;

    public BrevoEmailSender(
        HttpClient httpClient,
        IOptions<EmailSettings> settings,
        IHostEnvironment environment,
        ILogger<BrevoEmailSender> logger,
        IEmailSuppressionStore? suppressionStore = null,
        IEmailTemplateRenderer? templateRenderer = null)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _environment = environment;
        _logger = logger;
        _suppressionStore = suppressionStore;
        _templateRenderer = templateRenderer ?? BilingualEmailTemplateRenderer.Default;
    }

    public Task SendPasswordResetAsync(
        string toEmail,
        string resetLink,
        CancellationToken cancellationToken) =>
        SendPasswordResetAsync(toEmail, resetLink, Guid.NewGuid(), cancellationToken);

    public Task SendPasswordResetAsync(
        string toEmail,
        string resetLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderPasswordReset(resetLink),
            "PasswordReset",
            outboxMessageId,
            cancellationToken);

    public Task SendEmailConfirmationAsync(
        string toEmail,
        string confirmationLink,
        CancellationToken cancellationToken) =>
        SendEmailConfirmationAsync(toEmail, confirmationLink, Guid.NewGuid(), cancellationToken);

    public Task SendEmailConfirmationAsync(
        string toEmail,
        string confirmationLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderEmailConfirmation(confirmationLink),
            "EmailConfirmation",
            outboxMessageId,
            cancellationToken);

    public Task SendSecurityNotificationAsync(
        string toEmail,
        string subject,
        string message,
        CancellationToken cancellationToken) =>
        SendAsync(
            toEmail,
            _templateRenderer.RenderSecurityNotification(subject, message),
            "SecurityNotification",
            Guid.NewGuid(),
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
        string storeName,
        string invitationLink,
        Guid outboxMessageId,
        CancellationToken cancellationToken) =>
        SendMerchantInvitationAsync(
            toEmail,
            storeName,
            invitationLink,
            MerchantInvitationEmailKind.StoreManager,
            outboxMessageId,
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
            outboxMessageId,
            cancellationToken);

    private async Task SendAsync(
        string toEmail,
        EmailContent content,
        string category,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (idempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("A non-empty email idempotency key is required.", nameof(idempotencyKey));
        }

        if (string.IsNullOrWhiteSpace(_settings.BrevoApiKey) ||
            string.IsNullOrWhiteSpace(_settings.FromAddress))
        {
            if (_environment.IsDevelopment())
            {
                _logger.LogInformation(
                    "Email delivery skipped in Development because Brevo credentials or sender settings are not configured. Category={Category} OutboxMessageId={OutboxMessageId}",
                    category,
                    idempotencyKey);
                return;
            }

            _logger.LogError(
                "Email delivery failed because Brevo is not configured in {Environment}. Category={Category} OutboxMessageId={OutboxMessageId}",
                _environment.EnvironmentName,
                category,
                idempotencyKey);
            throw new InvalidOperationException("Brevo email delivery is not configured for this environment.");
        }

        if (!MailAddress.TryCreate(toEmail.Trim(), out _))
        {
            throw new FormatException("The transactional email recipient address is invalid.");
        }

        if (_suppressionStore is not null &&
            await _suppressionStore.IsSuppressedAsync(toEmail, cancellationToken))
        {
            _logger.LogWarning(
                "Audit: BrevoEmailDeliverySkippedSuppressed Category={Category} OutboxMessageId={OutboxMessageId}",
                category,
                idempotencyKey);
            return;
        }

        if (!MailAddress.TryCreate(_settings.FromAddress.Trim(), out var senderAddress) ||
            senderAddress is null)
        {
            throw new FormatException("The configured transactional email sender address is invalid.");
        }

        var timeoutSeconds = Math.Clamp(_settings.TimeoutSeconds, 1, 120);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var payload = new BrevoTransactionalEmailRequest(
            new BrevoSender(_settings.FromName, senderAddress.Address),
            [new BrevoRecipient(toEmail.Trim())],
            content.Subject,
            content.HtmlBody,
            content.TextBody,
            ["retailflow", category],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["idempotencyKey"] = idempotencyKey.ToString("D")
            });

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

            var responseBody = await response.Content.ReadAsStringAsync(timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                if (IsDuplicateIdempotencyResponse(responseBody))
                {
                    // Brevo documents duplicate_parameter for a reused idempotency key inside its 30-minute TTL.
                    // The provider has already accepted the original request, so complete this outbox delivery.
                    _logger.LogInformation(
                        "Audit: Brevo confirmed an idempotent duplicate; treating the original request as accepted. Category={Category} OutboxMessageId={OutboxMessageId}",
                        category,
                        idempotencyKey);
                    return;
                }

                throw new HttpRequestException(
                    $"Brevo transactional email request failed with HTTP {(int)response.StatusCode} ({response.StatusCode}).",
                    inner: null,
                    response.StatusCode);
            }

            var providerMessageId = TryReadProviderMessageId(responseBody);
            _logger.LogInformation(
                "Audit: Transactional email accepted by Brevo. Category={Category} HttpStatusCode={StatusCode} OutboxMessageId={OutboxMessageId} ProviderMessageId={ProviderMessageId}",
                category,
                (int)response.StatusCode,
                idempotencyKey,
                providerMessageId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogError(
                ex,
                "Brevo delivery timed out after {TimeoutSeconds}s. Category={Category} OutboxMessageId={OutboxMessageId}",
                timeoutSeconds,
                category,
                idempotencyKey);
            throw new TimeoutException($"Brevo delivery timed out after {timeoutSeconds} seconds.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                ex,
                "Brevo delivery request failed. HttpStatusCode={StatusCode} Category={Category} OutboxMessageId={OutboxMessageId}",
                ex.StatusCode is null ? null : (int)ex.StatusCode.Value,
                category,
                idempotencyKey);
            throw;
        }
    }

    private static bool IsDuplicateIdempotencyResponse(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("code", out var code) &&
                   code.ValueKind == JsonValueKind.String &&
                   string.Equals(code.GetString(), "duplicate_parameter", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? TryReadProviderMessageId(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("messageId", out var messageId) &&
                   messageId.ValueKind == JsonValueKind.String
                ? messageId.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record BrevoTransactionalEmailRequest(
        BrevoSender Sender,
        IReadOnlyList<BrevoRecipient> To,
        string Subject,
        string HtmlContent,
        string TextContent,
        IReadOnlyList<string> Tags,
        IReadOnlyDictionary<string, string> Headers);

    private sealed record BrevoSender(string Name, string Email);

    private sealed record BrevoRecipient(string Email);
}
