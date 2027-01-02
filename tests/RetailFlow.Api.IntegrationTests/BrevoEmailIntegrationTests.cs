using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Tier 3 verification for Brevo Transactional Email API and Bounce/Complaint Webhook (D-06 / ADR-011).
/// </summary>
public sealed class BrevoEmailIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public BrevoEmailIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task BrevoWebhook_Unconfigured_FailsClosedWith503()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString
                    });
                });
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        using var resp = await client.PostAsJsonAsync(
            "/api/webhooks/email/brevo",
            new { @event = "hard_bounce", email = "bounced@example.com" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
    }

    [Fact]
    public async Task BrevoWebhook_RejectsUnauthenticatedRequests_AndSuppressesHardBounce_AndSkipsSuppressedSend()
    {
        const string webhookSecret = "brevo-webhook-secret-token-2026-abcdef123456";
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var bouncedEmail = $"bounced-{suffix}@example.com";
        var activeEmail = $"active-{suffix}@example.com";

        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:BrevoWebhookSecret"] = webhookSecret
                    });
                });
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        // 1. Missing Bearer token -> 401 Unauthorized
        using var missingAuthResp = await client.PostAsJsonAsync(
            "/api/webhooks/email/brevo",
            new { @event = "hard_bounce", email = bouncedEmail });
        Assert.Equal(HttpStatusCode.Unauthorized, missingAuthResp.StatusCode);

        // 2. Wrong Bearer token -> 401 Unauthorized
        using var wrongAuthReq = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/email/brevo");
        wrongAuthReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-token");
        wrongAuthReq.Content = JsonContent.Create(new { @event = "hard_bounce", email = bouncedEmail });
        using var wrongAuthResp = await client.SendAsync(wrongAuthReq);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongAuthResp.StatusCode);

        // 3. Valid Bearer token + hard_bounce -> 200 OK (and idempotent on replay)
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var validReq = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/email/brevo");
            validReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", webhookSecret);
            validReq.Content = JsonContent.Create(new
            {
                @event = "hard_bounce",
                email = bouncedEmail,
                reason = "Unknown user",
                ts_event = 1780756215L
            });
            using var validResp = await client.SendAsync(validReq);
            Assert.Equal(HttpStatusCode.OK, validResp.StatusCode);
        }

        // 4. Verify suppression persisted in SQL and BrevoEmailSender skips suppressed recipient
        await using var scope = factory.Services.CreateAsyncScope();
        var suppressionStore = scope.ServiceProvider.GetRequiredService<IEmailSuppressionStore>();
        Assert.True(await suppressionStore.IsSuppressedAsync(bouncedEmail));
        Assert.False(await suppressionStore.IsSuppressedAsync(activeEmail));

        var handler = new RecordingBrevoHandler();
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") };
        var settings = Options.Create(new EmailSettings
        {
            Provider = "Brevo",
            BrevoApiKey = "xkeysib-test-secret-do-not-leak",
            FromAddress = "noreply@retailflow.test",
            BrevoSenderName = "RetailFlow Test",
            PublicBaseUrl = "https://retail.example.com",
            PlatformPortalBaseUrl = "https://platform.example.com",
            CompanyPortalBaseUrl = "https://company.example.com",
            MerchantPortalBaseUrl = "https://merchant.example.com",
            StorefrontPortalBaseUrl = "https://storefront.example.com",
        });
        var env = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var sender = new BrevoEmailSender(httpClient, settings, env, NullLogger<BrevoEmailSender>.Instance, suppressionStore);

        // Suppressed recipient: HTTP API must NOT be called
        await sender.SendEmailConfirmationAsync(bouncedEmail, "https://retail.example.com/s/demo/confirm-email?userId=1&token=abc", CancellationToken.None);
        Assert.Empty(handler.Requests);

        // Active recipient: HTTP API called with Brevo v3/smtp/email schema
        await sender.SendEmailConfirmationAsync(activeEmail, "https://retail.example.com/s/demo/confirm-email?userId=2&token=xyz", CancellationToken.None);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", sent.Uri);
        Assert.Equal("xkeysib-test-secret-do-not-leak", sent.ApiKeyHeader);
        using var jsonDoc = JsonDocument.Parse(sent.Body);
        Assert.Equal("noreply@retailflow.test", jsonDoc.RootElement.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal(activeEmail, jsonDoc.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
        var tags = jsonDoc.RootElement.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToArray();
        Assert.Contains("retailflow", tags);
    }

    [Fact]
    public async Task EmailSuppressionStore_PropagatesNonDuplicatePersistenceFailures()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString
                    });
                });
            });

        await using var scope = factory.Services.CreateAsyncScope();
        var suppressionStore = scope.ServiceProvider.GetRequiredService<IEmailSuppressionStore>();

        // EventType is persisted in nvarchar(32). A truncation error is not an idempotent
        // duplicate-key race and must not be swallowed/acknowledged as a successful webhook.
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            suppressionStore.RecordSuppressionAsync(
                $"invalid-event-{suffix}@example.com",
                new string('x', 33),
                "message-id",
                "invalid event type",
                CancellationToken.None));

        Assert.False(await suppressionStore.IsSuppressedAsync($"invalid-event-{suffix}@example.com"));
    }

    [Fact]
    public void EmailSettingsValidator_ValidatesBrevoProviderInProduction()
    {
        var prodValidator = new EmailSettingsValidator(isDevelopment: false);

        var missingKey = prodValidator.Validate(null, new EmailSettings
        {
            Provider = "Brevo",
            FromAddress = "noreply@retailflow.test",
            PublicBaseUrl = "https://retail.example.com",
            PlatformPortalBaseUrl = "https://platform.example.com",
            CompanyPortalBaseUrl = "https://company.example.com",
            MerchantPortalBaseUrl = "https://merchant.example.com",
            StorefrontPortalBaseUrl = "https://storefront.example.com",
            BrevoBaseUrl = "https://api.brevo.com/v3/"
        });
        Assert.True(missingKey.Failed);

        var invalidProvider = prodValidator.Validate(null, new EmailSettings
        {
            Provider = "UnknownProvider",
            FromAddress = "noreply@retailflow.test",
            PublicBaseUrl = "https://retail.example.com"
        });
        Assert.True(invalidProvider.Failed);

        var validBrevo = prodValidator.Validate(null, new EmailSettings
        {
            Provider = "Brevo",
            BrevoApiKey = "xkeysib-valid-key",
            FromAddress = "noreply@retailflow.test",
            PublicBaseUrl = "https://retail.example.com",
            PlatformPortalBaseUrl = "https://platform.example.com",
            CompanyPortalBaseUrl = "https://company.example.com",
            MerchantPortalBaseUrl = "https://merchant.example.com",
            StorefrontPortalBaseUrl = "https://storefront.example.com",
            BrevoBaseUrl = "https://api.brevo.com/v3/"
        });
        Assert.True(validBrevo.Succeeded);
    }

    private sealed class RecordingBrevoHandler : HttpMessageHandler
    {
        public List<(string Uri, string? ApiKeyHeader, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("api-key", out var values);
            Requests.Add((request.RequestUri!.ToString(), values?.FirstOrDefault(), body));
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("{\"messageId\":\"<test@brevo>\"}", System.Text.Encoding.UTF8, "application/json")
            };
        }
    }
}
