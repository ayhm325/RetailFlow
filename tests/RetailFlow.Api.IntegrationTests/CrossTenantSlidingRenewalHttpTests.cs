using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Full HTTP end-to-end regression test for RF-AUTH-01:
/// verifies that presenting a valid Store A cookie to Store B after half of the idle lifetime
/// suppresses sliding renewal, never throws inside Response.OnStarting, returns 403 on protected
/// routes and 200 on public routes, and leaves Store A's SessionTicket intact and unrenewed.
/// </summary>
public sealed class CrossTenantSlidingRenewalHttpTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public CrossTenantSlidingRenewalHttpTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task StoreACookie_SentToStoreBAfterHalfIdleLifetime_DoesNotRenewOrCrashAndPreservesSession()
    {
        var t0 = DateTimeOffset.UtcNow;
        var timeProvider = new MutableTimeProvider(t0);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Renewal Store A", $"ren-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, t0);
        var storeB = Store.Create(Guid.NewGuid(), "Renewal Store B", $"ren-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, t0);
        const string password = "Strong!Password#2026";
        Guid userId = Guid.Empty;

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false));
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false));
            await db.SaveChangesAsync();
        }

        try
        {
            using var factory = CreateFactory(timeProvider);
            var (createdUserId, email) = await CreateCustomerAsync(factory, storeA.Id, password, t0);
            userId = createdUserId;

            using var client = TestPortalOriginsHelper.CreatePortalClient(
                factory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    HandleCookies = true,
                    AllowAutoRedirect = false
                });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            client.DefaultRequestHeaders.Add("Origin", TestPortalOriginsHelper.GetBaseUri(RetailFlow.Api.Auth.PortalKind.Storefront).GetLeftPart(UriPartial.Authority));

            // 1. Sign in to Store A at t0.
            var loginRes = await client.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/auth/login",
                new { email, password });
            Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);

            DateTimeOffset initialExpiresAtUtc;
            await using (var db = _fixture.CreateDbContext())
            {
                initialExpiresAtUtc = await db.SessionTickets
                    .AsNoTracking()
                    .Where(t => t.UserId == userId)
                    .Select(t => t.ExpiresAtUtc)
                    .SingleAsync();
            }

            // 2. Advance past half of Customer 12h idle lifetime (7h elapsed, 5h remaining).
            timeProvider.SetUtcNow(t0.AddHours(7));

            // 3. Public Store B request: 200 OK, no Set-Cookie, Store A ticket untouched.
            var storeBPublicRes = await client.GetAsync($"/api/stores/{storeB.Slug}/catalog/products");
            Assert.Equal(HttpStatusCode.OK, storeBPublicRes.StatusCode);
            Assert.False(storeBPublicRes.Headers.Contains("Set-Cookie"));

            await using (var db = _fixture.CreateDbContext())
            {
                var afterPublicExpires = await db.SessionTickets
                    .AsNoTracking()
                    .Where(t => t.UserId == userId)
                    .Select(t => t.ExpiresAtUtc)
                    .SingleAsync();
                Assert.Equal(initialExpiresAtUtc, afterPublicExpires);
            }

            // 4. Protected Store B request: 403 Forbidden (never 500), no Set-Cookie, Store A ticket untouched.
            var storeBProtectedRes = await client.GetAsync($"/api/stores/{storeB.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.Forbidden, storeBProtectedRes.StatusCode);
            Assert.False(storeBProtectedRes.Headers.Contains("Set-Cookie"));

            await using (var db = _fixture.CreateDbContext())
            {
                var afterProtectedExpires = await db.SessionTickets
                    .AsNoTracking()
                    .Where(t => t.UserId == userId)
                    .Select(t => t.ExpiresAtUtc)
                    .SingleAsync();
                Assert.Equal(initialExpiresAtUtc, afterProtectedExpires);
            }

            // 5. Protected Store A request: still 200 OK and now eligible to renew under Store A scope.
            var storeAMeRes = await client.GetAsync($"/api/stores/{storeA.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, storeAMeRes.StatusCode);

            await using (var db = _fixture.CreateDbContext())
            {
                var afterStoreARenewalExpires = await db.SessionTickets
                    .AsNoTracking()
                    .Where(t => t.UserId == userId)
                    .Select(t => t.ExpiresAtUtc)
                    .SingleAsync();
                Assert.True(afterStoreARenewalExpires > initialExpiresAtUtc);
            }
        }
        finally
        {
            await using var db = _fixture.CreateDbContext();
            if (userId != Guid.Empty)
            {
                await db.SessionTickets.Where(t => t.UserId == userId).ExecuteDeleteAsync();
                await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();
            }
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    private WebApplicationFactory<Program> CreateFactory(TimeProvider timeProvider)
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
                        ["RateLimiting:PermitLimit"] = "500",
                        ["RateLimiting:AuthPermitLimit"] = "500"
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton<TimeProvider>(timeProvider);
                    services.PostConfigure<CookieAuthenticationOptions>(
                        IdentityConstants.ApplicationScheme,
                        options => options.TimeProvider = timeProvider);
                    services.RemoveAll<ICompromisedPasswordChecker>();
                    services.AddSingleton<ICompromisedPasswordChecker, DeterministicCompromisedPasswordChecker>();
                });
            });
    }

    private static async Task<(Guid UserId, string Email)> CreateCustomerAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        string password,
        DateTimeOffset createdAtUtc)
    {
        var userId = Guid.NewGuid();
        var email = $"ren-{userId:N}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.CustomerRoleId,
                Name = IdentityRoleNames.Customer,
                NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = "Renewal Test Customer",
            StoreId = storeId,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = createdAtUtc
        };

        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, IdentityRoleNames.Customer)).Succeeded);
        return (userId, email);
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
    }

    private sealed class DeterministicCompromisedPasswordChecker : ICompromisedPasswordChecker
    {
        public Task<CompromisedPasswordCheckOutcome> CheckAsync(string normalizedPassword, CancellationToken cancellationToken = default) =>
            Task.FromResult(CompromisedPasswordCheckOutcome.NotCompromised);
    }
}
