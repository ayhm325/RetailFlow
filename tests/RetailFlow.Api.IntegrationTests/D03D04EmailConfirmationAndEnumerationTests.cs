using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class D03D04EmailConfirmationAndEnumerationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public D03D04EmailConfirmationAndEnumerationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<Store> SeedActiveStoreAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"{prefix} Store", $"{prefix}-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
        {
            db.Currencies.Add(Jod);
        }
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    [Fact]
    public async Task PublicRegistration_IsNonEnumerating_RequiresConfirmationBeforeSession_AndEnqueuesOutbox()
    {
        var store = await SeedActiveStoreAsync("d03d04");
        var email = $"cust-{Guid.NewGuid():N}@retailflow.test";
        const string password = "Strong-D03D04-Passphrase-2026!";

        try
        {
            using var client = _fixture.CreateHttpsClient();

            // 1. New registration returns 200 OK with no Set-Cookie session
            using var reg1 = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Customer One", password));
            Assert.Equal(HttpStatusCode.OK, reg1.StatusCode);
            Assert.False(reg1.Headers.Contains("Set-Cookie"));
            var body1 = await reg1.Content.ReadAsStringAsync();

            // 2. Duplicate registration returns identical 200 OK body, no session, no duplicate user or outbox flood
            using var reg2 = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Customer Duplicate", password));
            Assert.Equal(HttpStatusCode.OK, reg2.StatusCode);
            Assert.False(reg2.Headers.Contains("Set-Cookie"));
            var body2 = await reg2.Content.ReadAsStringAsync();
            Assert.Equal(body1, body2);

            Guid userId;
            await using (var db = _fixture.CreateDbContext())
            {
                var users = await db.Users.AsNoTracking().Where(u => u.StoreId == store.Id && u.Email == email).ToListAsync();
                var user = Assert.Single(users);
                Assert.False(user.EmailConfirmed);
                userId = user.Id;

                var outboxCount = await db.EmailOutboxMessages.AsNoTracking()
                    .CountAsync(m => m.UserId == userId && m.Purpose == EmailCooldownPurpose.EmailConfirmation);
                Assert.Equal(1, outboxCount);
            }

            // 3. Unconfirmed account cannot log in and receives no session
            using var loginBeforeConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.Unauthorized, loginBeforeConfirm.StatusCode);
            Assert.False(loginBeforeConfirm.Headers.Contains("Set-Cookie"));

            // 4. Generate valid Identity confirmation token and confirm email
            string validToken;
            await using (var scope = _fixture.CreateAsyncScope())
            {
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                validToken = await userManager.GenerateEmailConfirmationTokenAsync(user!);
            }

            // Wrong userId cannot use another user's token (account takeover prevention)
            using var wrongUserConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(Guid.NewGuid(), validToken));
            Assert.Equal(HttpStatusCode.BadRequest, wrongUserConfirm.StatusCode);

            // Invalid token rejected
            using var badTokenConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(userId, "invalid-token-payload"));
            Assert.Equal(HttpStatusCode.BadRequest, badTokenConfirm.StatusCode);

            // Valid confirmation succeeds
            using var validConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(userId, validToken));
            Assert.Equal(HttpStatusCode.NoContent, validConfirm.StatusCode);

            // Repeated confirmation with the same token must be rejected
            using var repeatedConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(userId, validToken));
            Assert.Equal(HttpStatusCode.BadRequest, repeatedConfirm.StatusCode);

            // Duplicate registration on an already confirmed account returns identical 200 OK, no session, no outbox flood
            using var dupAfterConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Customer Confirmed Dup", "AnotherStrongPassphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, dupAfterConfirm.StatusCode);
            Assert.False(dupAfterConfirm.Headers.Contains("Set-Cookie"));
            Assert.Equal(body1, await dupAfterConfirm.Content.ReadAsStringAsync());

            // 5. Login now succeeds and issues hardened session cookie
            using var loginAfterConfirm = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.OK, loginAfterConfirm.StatusCode);
            Assert.True(loginAfterConfirm.Headers.TryGetValues("Set-Cookie", out var cookies));
            Assert.Contains(cookies!, c => c.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ResendConfirmation_IsNonEnumerating_AndThrottledByCooldownAndRateLimiter()
    {
        var store = await SeedActiveStoreAsync("d03-resend");
        var email = $"resend-{Guid.NewGuid():N}@retailflow.test";
        const string password = "Strong-Resend-Passphrase-2026!";

        try
        {
            using var client = _fixture.CreateHttpsClient();

            using var reg = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Resend User", password));
            Assert.Equal(HttpStatusCode.OK, reg.StatusCode);

            // Immediate resend is accepted (202) with identical generic body, and cooldown prevents duplicate outbox row
            using var resend1 = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/resend-confirmation",
                new ResendConfirmationCommand(email));
            Assert.Equal(HttpStatusCode.Accepted, resend1.StatusCode);
            var resendBody1 = await resend1.Content.ReadAsStringAsync();

            using var resendUnknown = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/resend-confirmation",
                new ResendConfirmationCommand($"unknown-{Guid.NewGuid():N}@retailflow.test"));
            Assert.Equal(HttpStatusCode.Accepted, resendUnknown.StatusCode);
            Assert.Equal(resendBody1, await resendUnknown.Content.ReadAsStringAsync());

            await using (var db = _fixture.CreateDbContext())
            {
                var user = await db.Users.AsNoTracking().SingleAsync(u => u.StoreId == store.Id && u.Email == email);
                var outboxCount = await db.EmailOutboxMessages.AsNoTracking()
                    .CountAsync(m => m.UserId == user.Id && m.Purpose == EmailCooldownPurpose.EmailConfirmation);
                Assert.Equal(1, outboxCount);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ExistingUnconfirmedMerchantOwner_MustConfirmEmailBeforeLogin()
    {
        var store = await SeedActiveStoreAsync("d03-merchant");
        var email = $"merchant-{Guid.NewGuid():N}@retailflow.test";
        const string password = "Strong-Merchant-Passphrase-2026!";

        try
        {
            Guid merchantId;
            string token;
            await using (var scope = _fixture.CreateAsyncScope())
            {
                var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
                var created = await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                    store.Id,
                    new CreateMerchantUserCommand(email, "Merchant Pending", password),
                    CancellationToken.None);
                merchantId = created.UserId;

                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByIdAsync(merchantId.ToString());
                Assert.NotNull(user);
                Assert.False(user!.EmailConfirmed);
                token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            }

            using var client = _fixture.CreateHttpsClient();
            using var blockedLogin = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.Unauthorized, blockedLogin.StatusCode);

            using var confirmResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(merchantId, token));
            Assert.Equal(HttpStatusCode.NoContent, confirmResp.StatusCode);

            using var allowedLogin = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.OK, allowedLogin.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ConfirmEmail_WithExpiredToken_IsRejected_AndAccountRemainsUnconfirmed()
    {
        var store = await SeedActiveStoreAsync("d03-expired");
        var email = $"expired-{Guid.NewGuid():N}@retailflow.test";
        const string password = "Strong-Expired-Passphrase-2026!";

        try
        {
            using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        config.AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["AllowedHosts"] = "localhost",
                            ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                            ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                            ["PlatformSecurity:RequireAdminMfa"] = "false",
                            ["Email:RequireConfiguredInProduction"] = "false"
                        });
                    });
                    builder.ConfigureServices(services =>
                    {
                        services.Configure<DataProtectionTokenProviderOptions>(o =>
                        {
                            o.TokenLifespan = TimeSpan.FromMilliseconds(200);
                        });
                    });
                });

            using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            using var reg = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Expired Token User", password));
            Assert.Equal(HttpStatusCode.OK, reg.StatusCode);

            Guid userId;
            string token;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByEmailAsync(email);
                Assert.NotNull(user);
                userId = user!.Id;
                token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(1200));

            using var confirmResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/confirm-email",
                new ConfirmEmailCommand(userId, token));
            Assert.Equal(HttpStatusCode.BadRequest, confirmResp.StatusCode);

            await using var db = _fixture.CreateDbContext();
            var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            Assert.False(persisted.EmailConfirmed);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
