using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Security hardening verification tests for SEC-01 (auth rate limiting),
/// SEC-04 (password blocklist), SEC-09 (CSP & Permissions-Policy headers),
/// and SEC-10 (store auth tenant-claim match).
/// </summary>
public sealed class SecurityHardeningVerificationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public SecurityHardeningVerificationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateProductionFactory(
        int permitLimit = 100,
        int authPermitLimit = 20)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:PermitLimit"] = permitLimit.ToString(),
                        ["RateLimiting:AuthPermitLimit"] = authPermitLimit.ToString(),
                        ["RateLimiting:WindowSeconds"] = "60"
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });
    }

    [Fact]
    public async Task SEC01_AuthRateLimiting_CoversRegisterResendAndConfirmEndpoints()
    {
        await using var factory = CreateProductionFactory(permitLimit: 100, authPermitLimit: 2);
        using var client = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            RetailFlow.Api.Auth.PortalKind.Storefront,
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });

        // 1st and 2nd requests hit AuthPermitLimit=2 (404 for unknown slug, still counted by limiter)
        using var r1 = await client.PostAsJsonAsync("/api/stores/unknown-rl-store/auth/register", new RegisterCustomerCommand("a@b.com", "A", "Str0ngPassphrase!1"));
        using var r2 = await client.PostAsJsonAsync("/api/stores/unknown-rl-store/auth/resend-confirmation", new ResendConfirmationCommand("a@b.com"));
        Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);

        // 3rd sensitive auth request (/auth/confirm-email) MUST be throttled with 429
        using var r3 = await client.PostAsJsonAsync("/api/stores/unknown-rl-store/auth/confirm-email", new ConfirmEmailCommand(Guid.NewGuid(), "tok"));
        Assert.Equal(HttpStatusCode.TooManyRequests, r3.StatusCode);
    }

    [Fact]
    public async Task SEC01_AuthRateLimiting_CoversMfaChallengeAndAcceptInvitationEndpoints()
    {
        await using var factory = CreateProductionFactory(permitLimit: 100, authPermitLimit: 2);
        using var client = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            RetailFlow.Api.Auth.PortalKind.Storefront,
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");

        using var merchantClient = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            RetailFlow.Api.Auth.PortalKind.Merchant,
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });
        merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");

        // 1st and 2nd requests consume AuthPermitLimit=2 (404 for unknown slug, still counted by auth limiter)
        using var r1 = await client.PostAsJsonAsync("/api/stores/unknown-rl-mfa/auth/mfa/verify", new VerifyMfaChallengeCommand("000000"));
        using var r2 = await merchantClient.PostAsJsonAsync("/api/stores/unknown-rl-mfa/merchant/auth/accept-invitation", new AcceptMerchantInvitationCommand("tok", "Merchant", "Str0ngPassphrase!1"));
        Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);

        // 3rd sensitive MFA enrollment request MUST be throttled with 429 (not allowed up to PermitLimit=100)
        using var r3 = await client.PostAsJsonAsync("/api/stores/unknown-rl-mfa/auth/mfa/enroll/verify", new EnableTwoFactorCommand("000000"));
        Assert.Equal(HttpStatusCode.TooManyRequests, r3.StatusCode);
    }

    [Fact]
    public async Task SEC09_SecurityResponseHeaders_IncludeCspForApiAndPermissionsPolicy()
    {
        await using var factory = CreateProductionFactory();
        using var client = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            RetailFlow.Api.Auth.PortalKind.Storefront,
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });

        using var apiResp = await client.GetAsync("/api/stores/nonexistent-headers/catalog/categories");
        Assert.True(apiResp.Headers.TryGetValues("Permissions-Policy", out var permValues));
        Assert.Contains("camera=()", string.Join(",", permValues), StringComparison.Ordinal);

        Assert.True(apiResp.Headers.TryGetValues("Content-Security-Policy", out var cspValues));
        var csp = string.Join(";", cspValues);
        Assert.Contains("default-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SEC10_StoreAuthAuthenticatedEndpoints_RejectCrossStoreCookieWith403_WithoutRevokingOwnSession()
    {
        await using var factory = CreateProductionFactory();
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Auth A", $"autha-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Auth B", $"authb-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var clientB = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    HandleCookies = true,
                    AllowAutoRedirect = false
                });
            clientB.DefaultRequestHeaders.Add("X-CSRF", "1");

            const string pass = "CrossTenantAuth!2026";
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                clientB,
                storeB.Slug,
                storeB.Id,
                $"custb-{suffix}@retailflow.test",
                "Cust B",
                pass);

            // Cross-store /2fa/setup and /logout on Store A must return 403 Forbidden
            using var cross2fa = await clientB.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/auth/2fa/setup",
                new BeginTwoFactorSetupCommand(pass));
            Assert.Equal(HttpStatusCode.Forbidden, cross2fa.StatusCode);

            using var crossLogout = await clientB.PostAsync($"/api/stores/{storeA.Slug}/auth/logout", null);
            Assert.Equal(HttpStatusCode.Forbidden, crossLogout.StatusCode);

            // Store B's own session must still be valid
            using var ownMe = await clientB.GetAsync($"/api/stores/{storeB.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, ownMe.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task SEC04_PasswordValidator_RejectsExpandedCommonBreachedPasswords()
    {
        await using var factory = CreateProductionFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var validator = scope.ServiceProvider.GetRequiredService<IPasswordValidator<RetailFlowIdentityUser>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();

        var user = new RetailFlowIdentityUser
        {
            Id = Guid.NewGuid(),
            UserName = "sec04test",
            Email = "sec04@retailflow.test",
            DisplayName = "Sec04 User"
        };

        foreach (var weak in new[] { "qwerty1234567890", "password123456789", "administrator1234", "1234567890abcde" })
        {
            var res = await validator.ValidateAsync(userManager, user, weak);
            Assert.False(res.Succeeded, $"Expected '{weak}' to be rejected by password blocklist.");
        }
    }
}
