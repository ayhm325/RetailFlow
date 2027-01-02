using System.Net;
using System.Net.Http.Json;
using System.Text;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CookieSecurityHardeningTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public CookieSecurityHardeningTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateCustomFactory(bool configurePortalOrigins = false)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = configurePortalOrigins
                            ? "platform.retailflow.test;company.retailflow.test;merchant.retailflow.test;storefront.retailflow.test"
                            : "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    if (configurePortalOrigins)
                    {
                        values["PortalOrigins:Platform"] = "platform.retailflow.test";
                        values["PortalOrigins:Company"] = "company.retailflow.test";
                        values["PortalOrigins:Merchant"] = "merchant.retailflow.test";
                        values["PortalOrigins:Storefront"] = "storefront.retailflow.test";
                    }
                    config.AddInMemoryCollection(values);
                });
            });
    }

    private static string GetSessionSetCookieHeader(HttpResponseMessage response)
    {
        Assert.True(
            response.Headers.TryGetValues("Set-Cookie", out var setCookies),
            $"Expected Set-Cookie header on {(int)response.StatusCode} {response.RequestMessage?.RequestUri}.");

        var sessionCookie = setCookies!.FirstOrDefault(
            c => c.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal));
        Assert.NotNull(sessionCookie);
        return sessionCookie!;
    }

    private static void AssertSessionCookieHardening(
        string setCookieHeader,
        string? rawBody,
        params string[] forbiddenPiiFragments)
    {
        var segments = setCookieHeader.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(segments);

        var nameValue = segments[0];
        Assert.StartsWith("__Host-RetailFlow.Session=", nameValue, StringComparison.Ordinal);

        var eqIdx = nameValue.IndexOf('=');
        var cookieValue = nameValue[(eqIdx + 1)..];
        Assert.False(string.IsNullOrWhiteSpace(cookieValue));
        Assert.True(
            Encoding.UTF8.GetByteCount(nameValue) <= 4096,
            $"Expected cookie name+value <= 4096 bytes, got {Encoding.UTF8.GetByteCount(nameValue)} bytes.");

        Assert.Contains(segments, s => string.Equals(s, "secure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(segments, s => string.Equals(s, "httponly", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(segments, s => string.Equals(s, "samesite=lax", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(segments, s => string.Equals(s, "path=/", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(segments, s => s.StartsWith("domain=", StringComparison.OrdinalIgnoreCase));

        var decodedValue = Uri.UnescapeDataString(cookieValue);
        foreach (var fragment in forbiddenPiiFragments)
        {
            if (!string.IsNullOrWhiteSpace(fragment))
            {
                Assert.DoesNotContain(fragment, decodedValue, StringComparison.OrdinalIgnoreCase);
            }
        }

        if (rawBody is not null)
        {
            Assert.DoesNotContain(cookieValue, rawBody, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SessionCookie_StoreRegisterLoginAndPlatformLogin_EnforceAllAsvsV33AttributesAndNoPii()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Cookie Store", $"cookie-store-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            const string customerPass = "Cookie-Customer-Pass-2026!";
            var customerEmail = $"cookie-cust-{suffix}@retailflow.test";
            const string customerName = "Cookie Test Customer";

            await using var factory = CreateCustomFactory();
            using var regClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            using var regResp = await regClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(customerEmail, customerName, customerPass));
            Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);
            Assert.False(regResp.Headers.Contains("Set-Cookie"));

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, customerEmail);

            using var loginClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var loginResp = await loginClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(customerEmail, customerPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            var loginBody = await loginResp.Content.ReadAsStringAsync();
            var loginSetCookie = GetSessionSetCookieHeader(loginResp);
            AssertSessionCookieHardening(loginSetCookie, loginBody, customerEmail, customerName, store.Slug, store.Id.ToString("N"));

            // Platform Admin login
            var adminId = Guid.NewGuid();
            var adminEmail = $"cookie-admin-{suffix}@retailflow.test";
            const string adminPass = "Cookie-Platform-Admin-2026!";

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

                if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
                {
                    await roleManager.CreateAsync(new RetailFlowIdentityRole
                    {
                        Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                        Name = IdentityRoleNames.PlatformAdmin,
                        NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                    });
                }

                var admin = new RetailFlowIdentityUser
                {
                    Id = adminId,
                    UserName = adminId.ToString("N"),
                    Email = adminEmail,
                    DisplayName = "Cookie Platform Admin",
                    StoreId = null,
                    IdentityCategory = IdentityCategory.PlatformAdmin,
                    IsActive = true,
                    EmailConfirmed = true,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };

                var create = await userManager.CreateAsync(admin, adminPass);
                Assert.True(create.Succeeded);
                var addRole = await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin);
                Assert.True(addRole.Succeeded);
            }

            using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var adminLoginResp = await adminClient.PostAsJsonAsync(
                "/api/platform/auth/login",
                new LoginCommand(adminEmail, adminPass));
            Assert.Equal(HttpStatusCode.OK, adminLoginResp.StatusCode);

            var adminBody = await adminLoginResp.Content.ReadAsStringAsync();
            var adminSetCookie = GetSessionSetCookieHeader(adminLoginResp);
            AssertSessionCookieHardening(adminSetCookie, adminBody, adminEmail, "Cookie Platform Admin", adminId.ToString("N"));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task Logout_StoreSession_ExpiresCookieWithHardenedAttributesAndRevokesTicket()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Cookie Logout", $"cookie-logout-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var regEmail = $"logout-{suffix}@retailflow.test";
            const string regPass = "Logout-Passphrase-2026!";
            using var regResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(regEmail, "Logout User", regPass));
            Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

            await using (var scope = _fixture.CreateAsyncScope())
            {
                await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(scope.ServiceProvider, store.Id, regEmail);
            }

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(regEmail, regPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            var issuedCookieHeader = GetSessionSetCookieHeader(loginResp);
            var cookiePair = issuedCookieHeader.Split(';', 2)[0];

            using var logoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/auth/logout");
            logoutReq.Headers.Add("X-CSRF", "1");
            using var logoutResp = await client.SendAsync(logoutReq);
            Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);
            Assert.True(logoutResp.Headers.TryGetValues("Clear-Site-Data", out var clearSiteDataValues));
            Assert.Contains("\"storage\"", clearSiteDataValues);
            Assert.DoesNotContain(clearSiteDataValues, value => value.Contains("\"cookies\"", StringComparison.OrdinalIgnoreCase));

            var logoutSetCookie = GetSessionSetCookieHeader(logoutResp);
            var segments = logoutSetCookie.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Assert.StartsWith("__Host-RetailFlow.Session=", segments[0], StringComparison.Ordinal);
            Assert.Contains(segments, s => string.Equals(s, "secure", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(segments, s => string.Equals(s, "httponly", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(segments, s => string.Equals(s, "samesite=lax", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(segments, s => string.Equals(s, "path=/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(segments, s => s.StartsWith("domain=", StringComparison.OrdinalIgnoreCase));

            // Replay old cookie against /auth/me using a fresh handler -> must be 401
            using var replayClient = _fixture.CreateHttpsClient();
            using var replayReq = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{store.Slug}/auth/me");
            replayReq.Headers.Add("Cookie", cookiePair);
            using var replayResp = await replayClient.SendAsync(replayReq);
            Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task PortalSession_RejectsCopiedCookieOnSiblingPortalAndInvalidatesAfterIdentityCategoryChange()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Portal Boundary", $"portal-boundary-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory(configurePortalOrigins: true);
            using var storefrontClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://storefront.retailflow.test"),
                AllowAutoRedirect = false
            });

            var email = $"portal-customer-{suffix}@retailflow.test";
            const string password = "Portal-Boundary-Passphrase-2027!";
            using var register = await storefrontClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Portal Boundary Customer", password));
            Assert.Equal(HttpStatusCode.OK, register.StatusCode);

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, email);

            using var login = await storefrontClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            var cookieHeader = GetSessionSetCookieHeader(login);
            var cookiePair = cookieHeader.Split(';', 2)[0];

            // The current portal and category combination is valid.
            using var ownPortal = await storefrontClient.GetAsync($"/api/stores/{store.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, ownPortal.StatusCode);

            // Simulate an attacker manually copying the host-only cookie to the Merchant portal.
            using var merchantClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://merchant.retailflow.test"),
                AllowAutoRedirect = false
            });
            using var copiedCookieRequest = new HttpRequestMessage(
                HttpMethod.Get,
                $"/api/stores/{store.Slug}/merchant/overview/summary");
            copiedCookieRequest.Headers.Add("Cookie", cookiePair);
            using var copiedCookieResponse = await merchantClient.SendAsync(copiedCookieRequest);
            Assert.Equal(HttpStatusCode.Unauthorized, copiedCookieResponse.StatusCode);

            Guid userId;
            await using (var db = _fixture.CreateDbContext())
            {
                userId = await db.Users
                    .Where(user => user.NormalizedEmail == email.ToUpperInvariant())
                    .Select(user => user.Id)
                    .SingleAsync();

                // Changing the persisted category must invalidate all old sessions carrying storefront.
                await db.Users
                    .Where(user => user.Id == userId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        user => user.IdentityCategory,
                        IdentityCategory.StoreManager));
            }

            using var staleCookieRequest = new HttpRequestMessage(
                HttpMethod.Get,
                $"/api/stores/{store.Slug}/auth/me");
            staleCookieRequest.Headers.Add("Cookie", cookiePair);
            using var staleCookieResponse = await storefrontClient.SendAsync(staleCookieRequest);
            Assert.Equal(HttpStatusCode.Unauthorized, staleCookieResponse.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ExternalAndTwoFactorRememberMeSchemes_AreExplicitlyHardenedInOptions()
    {
        await using var factory = CreateCustomFactory();
        var optionsMonitor = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();

        foreach (var scheme in new[] { IdentityConstants.ExternalScheme, IdentityConstants.TwoFactorRememberMeScheme })
        {
            var opts = optionsMonitor.Get(scheme);
            Assert.NotNull(opts.Cookie.Name);
            Assert.StartsWith("__Host-", opts.Cookie.Name, StringComparison.Ordinal);
            Assert.True(opts.Cookie.HttpOnly, $"Expected HttpOnly=true for {scheme}.");
            Assert.Equal(SameSiteMode.Strict, opts.Cookie.SameSite);
            Assert.Equal(CookieSecurePolicy.Always, opts.Cookie.SecurePolicy);
            Assert.Equal("/", opts.Cookie.Path);
            Assert.Null(opts.Cookie.Domain);
        }
    }
}
