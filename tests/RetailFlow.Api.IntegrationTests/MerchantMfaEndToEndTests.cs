using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantMfaEndToEndTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantMfaEndToEndTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateProductionFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "retail.example.com",
                    ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                    ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["BreachedPassword:Enabled"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(new byte[64]),
                    ["EmailOutbox:MinimumDispatchDelayMs"] = "100",
                    ["PlatformSecurity:RequireAdminInProduction"] = "false",
                    ["PlatformSecurity:RequireAdminMfa"] = "true",
                    ["PlatformSecurity:RequireMerchantMfa"] = "true"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                cfg.AddInMemoryCollection(values);
            });
            TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
        });
    }

    private async Task<(Guid StoreId, string StoreSlug, Guid MerchantId, string MerchantEmail, Guid CustomerId, string CustomerEmail)> SeedStoreAndUsersAsync(
        WebApplicationFactory<Program> factory,
        string password)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeId = Guid.NewGuid();
        var storeSlug = $"mmfa-{suffix}";
        var merchantId = Guid.NewGuid();
        var merchantEmail = $"merchant-{suffix}@retailflow.test";
        var customerId = Guid.NewGuid();
        var customerEmail = $"customer-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
        var currency = await db.Currencies.FirstAsync(c => c.Code == "JOD");
        var store = Store.Create(storeId, $"Store {suffix}", storeSlug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", true, false);
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();

        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.MerchantOwner))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                Name = IdentityRoleNames.MerchantOwner,
                NormalizedName = IdentityRoleNames.MerchantOwner.ToUpperInvariant()
            });
        }

        if (!await roleManager.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.CustomerRoleId,
                Name = IdentityRoleNames.Customer,
                NormalizedName = IdentityRoleNames.Customer.ToUpperInvariant()
            });
        }

        var merchant = new RetailFlowIdentityUser
        {
            Id = merchantId,
            StoreId = storeId,
            UserName = $"{storeId:N}:{merchantEmail}",
            Email = merchantEmail,
            EmailConfirmed = true,
            DisplayName = "Merchant Owner",
            IsActive = true
        };
        var createMerchant = await userManager.CreateAsync(merchant, password);
        Assert.True(createMerchant.Succeeded, string.Join("; ", createMerchant.Errors.Select(e => $"{e.Code}: {e.Description}")));
        var addMerchantRole = await userManager.AddToRoleAsync(merchant, IdentityRoleNames.MerchantOwner);
        Assert.True(addMerchantRole.Succeeded, string.Join("; ", addMerchantRole.Errors.Select(e => $"{e.Code}: {e.Description}")));

        var customer = new RetailFlowIdentityUser
        {
            Id = customerId,
            StoreId = storeId,
            UserName = $"{storeId:N}:{customerEmail}",
            Email = customerEmail,
            EmailConfirmed = true,
            DisplayName = "Customer",
            IsActive = true
        };
        var createCustomer = await userManager.CreateAsync(customer, password);
        Assert.True(createCustomer.Succeeded, string.Join("; ", createCustomer.Errors.Select(e => $"{e.Code}: {e.Description}")));
        var addCustomerRole = await userManager.AddToRoleAsync(customer, IdentityRoleNames.Customer);
        Assert.True(addCustomerRole.Succeeded, string.Join("; ", addCustomerRole.Errors.Select(e => $"{e.Code}: {e.Description}")));

        return (storeId, storeSlug, merchantId, merchantEmail, customerId, customerEmail);
    }

    [Fact]
    public async Task MerchantMfa_FullLifecycle_Enrollment_Verification_Recovery_Replay_Logout_And_CustomerUnaffected()
    {
        await using var factory = CreateProductionFactory();
        const string password = "MerchStrong!Pass2026";
        var (storeId, slug, merchantId, merchantEmail, _, customerEmail) = await SeedStoreAndUsersAsync(factory, password);
        var (otherStoreId, otherSlug, _, _, _, _) = await SeedStoreAndUsersAsync(factory, password);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = true
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            // 1. Login without MFA -> receives mfaChallengeType=enrollment, NO SessionTicket created, /me and /merchant/* return 401
            using var loginResp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", new LoginCommand(merchantEmail, password));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var loginJson = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(loginJson.GetProperty("mfaChallengeRequired").GetBoolean());
            Assert.Equal("enrollment", loginJson.GetProperty("mfaChallengeType").GetString());

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }

            using var meDenied = await client.GetAsync($"/api/stores/{slug}/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, meDenied.StatusCode);

            using var ordersDenied = await client.GetAsync($"/api/stores/{slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.Unauthorized, ordersDenied.StatusCode);

            // Challenge from Store A cannot be used on Store B (Tenant Isolation)
            using var crossStoreChallenge = await client.GetAsync($"/api/stores/{otherSlug}/auth/mfa/challenge");
            var crossJson = await crossStoreChallenge.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(crossJson.GetProperty("active").GetBoolean());

            // 2. Setup enrollment
            using var setupResp = await client.PostAsync($"/api/stores/{slug}/auth/mfa/enroll/setup", null);
            Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
            var setupDto = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            Assert.NotNull(setupDto);
            var secret = ExtractSecretFromUri(setupDto.AuthenticatorUri);

            // 3. Invalid TOTP fails enrollment and leaves MFA disabled
            using var badEnroll = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/enroll/verify", new EnableTwoFactorCommand("000000"));
            Assert.Equal(HttpStatusCode.BadRequest, badEnroll.StatusCode);

            // 4. Valid TOTP completes enrollment, returns 10 recovery codes, issues SessionTicket
            var validCode = ComputeTotp(secret, DateTimeOffset.UtcNow);
            using var goodEnroll = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/enroll/verify", new EnableTwoFactorCommand(validCode));
            Assert.Equal(HttpStatusCode.OK, goodEnroll.StatusCode);
            var completion = await goodEnroll.Content.ReadFromJsonAsync<MfaEnrollmentCompletionDto>();
            Assert.NotNull(completion);
            Assert.Equal(10, completion.RecoveryCodes.Count);
            Assert.Equal(AppRole.MerchantOwner, completion.User.Role);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.True(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }

            // Replay of consumed enrollment challenge is rejected
            using var replayEnroll = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/enroll/verify", new EnableTwoFactorCommand(validCode));
            Assert.Equal(HttpStatusCode.Unauthorized, replayEnroll.StatusCode);

            // Merchant endpoint succeeds after MFA completion
            using var ordersOk = await client.GetAsync($"/api/stores/{slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.OK, ordersOk.StatusCode);

            // Cross-store merchant access still returns 403 TENANT_MISMATCH
            using var crossTenantOrders = await client.GetAsync($"/api/stores/{otherSlug}/merchant/orders");
            Assert.Equal(HttpStatusCode.Forbidden, crossTenantOrders.StatusCode);
            var crossOrdersBody = await crossTenantOrders.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("TENANT_MISMATCH", crossOrdersBody.GetProperty("code").GetString());

            // 5. Logout clears SessionTicket
            using var logoutResp = await client.PostAsync($"/api/stores/{slug}/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }

            // 6. Login again with enrolled MFA -> verification challenge (no session until verified)
            using var login2 = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", new LoginCommand(merchantEmail, password));
            Assert.Equal(HttpStatusCode.OK, login2.StatusCode);
            var login2Json = await login2.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("verification", login2Json.GetProperty("mfaChallengeType").GetString());

            // Verify with single-use Recovery Code
            var rc = completion.RecoveryCodes[0];
            using var verifyRc = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/verify", new VerifyMfaChallengeCommand(RecoveryCode: rc));
            Assert.Equal(HttpStatusCode.OK, verifyRc.StatusCode);

            using var ordersAfterRc = await client.GetAsync($"/api/stores/{slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.OK, ordersAfterRc.StatusCode);

            // Logout and verify reusing the same recovery code fails
            await client.PostAsync($"/api/stores/{slug}/auth/logout", null);
            await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", new LoginCommand(merchantEmail, password));
            using var reuseRc = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/verify", new VerifyMfaChallengeCommand(RecoveryCode: rc));
            Assert.Equal(HttpStatusCode.BadRequest, reuseRc.StatusCode);

            // 7. Verify 2-step TOTP login (using next 30s time step within drift window to respect replay guard) and challenge expiration
            var totp2 = ComputeTotp(secret, DateTimeOffset.UtcNow.AddSeconds(30));
            using var verifyTotp = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/verify", new VerifyMfaChallengeCommand(TwoFactorCode: totp2));
            Assert.Equal(HttpStatusCode.OK, verifyTotp.StatusCode);

            // Replay of consumed verification challenge fails
            using var replayVerify = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/mfa/verify", new VerifyMfaChallengeCommand(TwoFactorCode: totp2));
            Assert.Equal(HttpStatusCode.Unauthorized, replayVerify.StatusCode);

            await client.PostAsync($"/api/stores/{slug}/auth/logout", null);

            // Expired challenge is rejected
            await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", new LoginCommand(merchantEmail, password));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                await db.MfaChallenges
                    .Where(c => c.UserId == merchantId && c.ConsumedAtUtc == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
            }
            using var expiredVerify = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/mfa/verify",
                new VerifyMfaChallengeCommand(TwoFactorCode: ComputeTotp(secret, DateTimeOffset.UtcNow)));
            Assert.Equal(HttpStatusCode.Unauthorized, expiredVerify.StatusCode);

            // 8. Customer authentication remains single-step without MFA
            using var customerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = true
            });
            customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var custLogin = await customerClient.PostAsJsonAsync($"/api/stores/{slug}/auth/login", new LoginCommand(customerEmail, password));
            Assert.Equal(HttpStatusCode.OK, custLogin.StatusCode);
            var custDto = await custLogin.Content.ReadFromJsonAsync<AuthenticatedUserDto>();
            Assert.NotNull(custDto);
            Assert.Equal(AppRole.Customer, custDto.Role);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId, otherStoreId);
        }
    }

    private static string ExtractSecretFromUri(string uri)
    {
        var query = new Uri(uri).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in query)
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && string.Equals(kv[0], "secret", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(kv[1]);
            }
        }
        throw new InvalidOperationException("No secret found in authenticator URI.");
    }

    private static string ComputeTotp(string base32Secret, DateTimeOffset utcNow)
    {
        var key = DecodeBase32(base32Secret);
        var step = utcNow.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);
        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] DecodeBase32(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = input.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        var output = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var ch in cleaned)
        {
            var val = alphabet.IndexOf(ch);
            if (val < 0) continue;
            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }
        return [.. output];
    }
}
