using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class D02HibpEndToEndTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public D02HibpEndToEndTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class StubCompromisedPasswordChecker(CompromisedPasswordCheckOutcome outcome) : ICompromisedPasswordChecker
    {
        public Task<CompromisedPasswordCheckOutcome> CheckAsync(
            string normalizedPassword,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(outcome);
    }

    private WebApplicationFactory<Program> CreateFactoryWithChecker(CompromisedPasswordCheckOutcome outcome)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:PermitLimit"] = "500",
                        ["RateLimiting:AuthPermitLimit"] = "500",
                        ["RateLimiting:AccountAuthPermitLimit"] = "500"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ICompromisedPasswordChecker>();
                    services.AddSingleton<ICompromisedPasswordChecker>(new StubCompromisedPasswordChecker(outcome));
                });
            });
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
    public async Task Register_WhenHibpUnavailable_FailsClosedWith503_AndCreatesNoAccount()
    {
        var store = await SeedActiveStoreAsync("d02-unavail-reg");
        var email = $"unavail-{Guid.NewGuid():N}@retailflow.test";

        try
        {
            using var factory = CreateFactoryWithChecker(CompromisedPasswordCheckOutcome.ServiceUnavailable);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Unavailable User", "Strong-Unique-Passphrase-2026!"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
            Assert.True(resp.Headers.Contains("Retry-After"));
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("password_screening_unavailable", json.GetProperty("code").GetString());

            await using var db = _fixture.CreateDbContext();
            Assert.False(await db.Users.AnyAsync(u => u.StoreId == store.Id && u.Email == email));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task Register_WhenHibpCompromised_RejectsWith400_AndCreatesNoAccount()
    {
        var store = await SeedActiveStoreAsync("d02-comp-reg");
        var email = $"comp-{Guid.NewGuid():N}@retailflow.test";

        try
        {
            using var factory = CreateFactoryWithChecker(CompromisedPasswordCheckOutcome.Compromised);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Compromised User", "Strong-Unique-Passphrase-2026!"));

            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

            await using var db = _fixture.CreateDbContext();
            Assert.False(await db.Users.AnyAsync(u => u.StoreId == store.Id && u.Email == email));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ChangePassword_And_ResetPassword_WhenHibpUnavailable_FailClosedWith503_AndPreserveOldPassword()
    {
        var store = await SeedActiveStoreAsync("d02-unavail-pwd");
        var email = $"pwd-{Guid.NewGuid():N}@retailflow.test";
        const string originalPassword = "Original-Strong-Passphrase-2026!";
        const string newPassword = "Updated-Strong-Passphrase-2026!";

        try
        {
            Guid userId;
            string resetToken;

            using (var okFactory = CreateFactoryWithChecker(CompromisedPasswordCheckOutcome.NotCompromised))
            {
                using var okClient = okFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                using var reg = await okClient.PostAsJsonAsync(
                    $"/api/stores/{store.Slug}/auth/register",
                    new RegisterCustomerCommand(email, "Password User", originalPassword));
                Assert.Equal(HttpStatusCode.OK, reg.StatusCode);

                await using var scope = okFactory.Services.CreateAsyncScope();
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByEmailAsync(email);
                Assert.NotNull(user);
                userId = user!.Id;
                var confirmToken = await userManager.GenerateEmailConfirmationTokenAsync(user);
                Assert.True((await userManager.ConfirmEmailAsync(user, confirmToken)).Succeeded);
                resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
            }

            using var failFactory = CreateFactoryWithChecker(CompromisedPasswordCheckOutcome.ServiceUnavailable);
            using var client = failFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            // Login with original password succeeds (HIBP is NOT called on ordinary login)
            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, originalPassword));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // Change password fails closed with 503
            using var changeResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/change-password",
                new ChangePasswordCommand(originalPassword, newPassword));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, changeResp.StatusCode);
            var changeJson = await changeResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("password_screening_unavailable", changeJson.GetProperty("code").GetString());

            // Reset password fails closed with 503
            using var resetResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/reset-password",
                new ResetPasswordCommand(email, resetToken, newPassword));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, resetResp.StatusCode);
            var resetJson = await resetResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("password_screening_unavailable", resetJson.GetProperty("code").GetString());

            // Original password still works, new password was not persisted
            await using (var verifyScope = failFactory.Services.CreateAsyncScope())
            {
                var scopeAccessor = verifyScope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(store.Id));
                var userManager = verifyScope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                Assert.True(await userManager.CheckPasswordAsync(user!, originalPassword));
                Assert.False(await userManager.CheckPasswordAsync(user!, newPassword));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
