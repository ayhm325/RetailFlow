using System.Net;
using System.Text.Json;

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class BrevoEmailSenderTests
{
    private sealed class RecordingHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? ApiKey { get; private set; }
        public string? RequestBody { get; private set; }
        public int RequestCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            Method = request.Method;
            RequestUri = request.RequestUri;
            ApiKey = request.Headers.TryGetValues("api-key", out var values)
                ? values.SingleOrDefault()
                : null;
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("{\"messageId\":\"test-message-id\"}")
            };
        }
    }

    private sealed class DuplicateIdempotencyHandler : HttpMessageHandler
    {
        public List<string?> IdempotencyKeys { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(json);
            var idempotencyKey = document.RootElement
                .GetProperty("headers")
                .GetProperty("idempotencyKey")
                .GetString();
            IdempotencyKeys.Add(idempotencyKey);

            return IdempotencyKeys.Count == 1
                ? new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent("{\"messageId\":\"first-accepted-message\"}")
                }
                : new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"code\":\"duplicate_parameter\",\"message\":\"The idempotency key was already used.\"}")
                };
        }
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api.IntegrationTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static (BrevoEmailSender Sender, HttpClient Client) CreateSender(
        HttpMessageHandler handler,
        EmailSettings? settings = null,
        string environmentName = "Production")
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(BrevoEmailSender.ApiBaseAddress),
            Timeout = Timeout.InfiniteTimeSpan
        };

        var emailSettings = settings ?? new EmailSettings
        {
            Provider = "Brevo",
            BrevoApiKey = "test-brevo-api-key",
            FromName = "RetailFlow Tests",
            FromAddress = "noreply@example.com",
            TimeoutSeconds = 5
        };

        var sender = new BrevoEmailSender(
            client,
            Options.Create(emailSettings),
            new TestHostEnvironment(environmentName),
            NullLogger<BrevoEmailSender>.Instance);

        return (sender, client);
    }

    [Fact]
    public async Task SendEmailConfirmationAsync_PostsTransactionalMessageAndStableIdempotencyKey()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var (sender, client) = CreateSender(handler);
        var outboxMessageId = Guid.NewGuid();
        using (client)
        {
            await sender.SendEmailConfirmationAsync(
                "customer@example.com",
                "https://shop.example.com/confirm-email?token=test",
                outboxMessageId,
                CancellationToken.None);
        }

        Assert.Equal(1, handler.RequestCount);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", handler.RequestUri?.AbsoluteUri);
        Assert.Equal("test-brevo-api-key", handler.ApiKey);
        Assert.NotNull(handler.RequestBody);

        using var document = JsonDocument.Parse(handler.RequestBody);
        var root = document.RootElement;
        Assert.Equal("RetailFlow Tests", root.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("noreply@example.com", root.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("customer@example.com", root.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("تأكيد البريد الإلكتروني — RetailFlow Email Confirmation", root.GetProperty("subject").GetString());
        Assert.Equal(
            outboxMessageId.ToString("D"),
            root.GetProperty("headers").GetProperty("idempotencyKey").GetString());
        Assert.Contains(
            "https://shop.example.com/confirm-email?token=test",
            root.GetProperty("textContent").GetString(),
            StringComparison.Ordinal);
        var htmlContent = root.GetProperty("htmlContent").GetString();
        Assert.NotNull(htmlContent);
        Assert.Contains("تأكيد البريد الإلكتروني", htmlContent, StringComparison.Ordinal);
        Assert.Contains("Confirm Email Address", htmlContent, StringComparison.Ordinal);
        Assert.Contains("href=\"https://shop.example.com/confirm-email?token=test\"", htmlContent, StringComparison.Ordinal);
        Assert.Contains(
            "EmailConfirmation",
            root.GetProperty("tags").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task DuplicateIdempotencyResponse_IsTreatedAsPreviouslyAccepted()
    {
        var handler = new DuplicateIdempotencyHandler();
        var (sender, client) = CreateSender(handler);
        var outboxMessageId = Guid.NewGuid();
        using (client)
        {
            await sender.SendEmailConfirmationAsync(
                "customer@example.com",
                "https://shop.example.com/confirm-email?token=first",
                outboxMessageId,
                CancellationToken.None);

            // Simulates the same outbox item being retried after the provider accepted the first request
            // but the original HTTP response was lost by the caller.
            await sender.SendEmailConfirmationAsync(
                "customer@example.com",
                "https://shop.example.com/confirm-email?token=retry",
                outboxMessageId,
                CancellationToken.None);
        }

        Assert.Equal(2, handler.IdempotencyKeys.Count);
        Assert.All(handler.IdempotencyKeys, key => Assert.Equal(outboxMessageId.ToString("D"), key));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.RequestTimeout, false)]
    [InlineData(HttpStatusCode.BadGateway, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.Forbidden, true)]
    public void EmailOutbox_ClassifiesBrevoHttpResponsesForRetry(
        HttpStatusCode statusCode,
        bool expectedPermanent)
    {
        var exception = new HttpRequestException(
            "Brevo test response.",
            inner: null,
            statusCode);

        var (failureCode, isPermanent) =
            EmailOutboxProcessor.ClassifyFailure(exception, reachedEmailProvider: true);

        Assert.Equal(expectedPermanent, isPermanent);
        Assert.Equal($"ProviderHttp_{(int)statusCode}", failureCode);
    }

    [Fact]
    public async Task DevelopmentWithoutBrevoCredentials_SkipsWithoutCallingProvider()
    {
        var handler = new RecordingHandler(HttpStatusCode.InternalServerError);
        var settings = new EmailSettings
        {
            Provider = "Brevo",
            FromAddress = "noreply@example.com"
        };
        var (sender, client) = CreateSender(handler, settings, Environments.Development);
        using (client)
        {
            await sender.SendEmailConfirmationAsync(
                "customer@example.com",
                "http://localhost/confirm-email",
                CancellationToken.None);
        }

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task ProductionWithoutBrevoCredentials_FailsInsteadOfSilentlySkipping()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var settings = new EmailSettings
        {
            Provider = "Brevo",
            FromAddress = "noreply@example.com"
        };
        var (sender, client) = CreateSender(handler, settings, Environments.Production);
        using (client)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                sender.SendPasswordResetAsync(
                    "customer@example.com",
                    "https://shop.example.com/reset",
                    CancellationToken.None));
        }

        Assert.Equal(0, handler.RequestCount);
    }
}
