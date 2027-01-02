using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Api.Auth;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// SEC-06: SQL Session Ticket Payload Protection tests (Tests 1-14)
/// backed by real SQL Server via DisposableSqlTestDatabase.
/// </summary>
[Collection("DataProtectionSql")]
public sealed class SqlSessionTicketPayloadProtectionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public SqlSessionTicketPayloadProtectionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateProductionFactory(
        Dictionary<string, string?>? certSettings = null,
        string? applicationNameOverride = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Production);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "platform.example.com;company.example.com;merchant.example.com;storefront.example.com",
                        ["PortalOrigins:Platform"] = "platform.example.com",
                        ["PortalOrigins:Company"] = "company.example.com",
                        ["PortalOrigins:Merchant"] = "merchant.example.com",
                        ["PortalOrigins:Storefront"] = "storefront.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };

                    if (certSettings is not null)
                    {
                        foreach (var kvp in certSettings)
                        {
                            values[kvp.Key] = kvp.Value;
                        }
                        values.TryAdd("RateLimiting:RedisConnectionString", TestRedisConfigurationHelper.TestRedisConnectionString);
                        values.TryAdd("RateLimiting:HmacKeyBase64", TestRedisConfigurationHelper.TestHmacKeyBase64);
                    }
                    else
                    {
                        TestDataProtectionCertHelper.ApplyTestCertificate(values);
                        TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    }

                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);

                if (!string.IsNullOrWhiteSpace(applicationNameOverride))
                {
                    builder.ConfigureServices(services =>
                    {
                        services.AddDataProtection().SetApplicationName(applicationNameOverride);
                    });
                }
            });
    }

    private async Task<(Guid StoreId, string Slug, Guid UserId, string Email)> SeedStoreAndCustomerAsync(
        WebApplicationFactory<Program> factory,
        string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"{prefix} Store", $"{prefix}-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var userId = Guid.NewGuid();
        var email = $"sec06-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForStore(store.Id));
        var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var rm = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await rm.RoleExistsAsync(IdentityRoleNames.Customer))
        {
            await rm.CreateAsync(new RetailFlowIdentityRole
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
            DisplayName = "SEC06 User",
            StoreId = store.Id,
            IsActive = true,
            TwoFactorEnabled = true,
            MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.True((await um.CreateAsync(user, "Sec06Passphrase!2026")).Succeeded);
        _userStamps[userId] = (await um.GetSecurityStampAsync(user))!;
        Assert.True((await um.AddToRoleAsync(user, IdentityRoleNames.Customer)).Succeeded);

        return (store.Id, store.Slug, userId, email);
    }

    private async Task CleanupAsync(Guid storeId, Guid userId)
    {
        await using var db = _fixture.CreateDbContext();
        await db.SessionTickets.Where(t => t.UserId == userId).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();
        await _fixture.DeleteStoresAsync(storeId);
    }

    private readonly Dictionary<Guid, string> _userStamps = new();

    private AuthenticationTicket CreateRichTicket(Guid userId, Guid storeId, string email)
    {
        var stamp = _userStamps.TryGetValue(userId, out var s) ? s : "stamp-12345";
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Name, "SEC06 User"),
            new Claim(ClaimTypes.Role, nameof(AppRole.Customer)),
            new Claim("store_id", storeId.ToString()),
            new Claim("rf:portal", "storefront"),
            new Claim("mfa_enrolled", "true"),
            new Claim("amr", "mfa"),
            new Claim("AspNet.Identity.SecurityStamp", stamp)
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme));
        var props = new AuthenticationProperties { IsPersistent = true };
        props.Items["custom_prop"] = "custom_val";
        return new AuthenticationTicket(principal, props, IdentityConstants.ApplicationScheme);
    }

    private static DefaultHttpContext CreateScopedHttpContext(IServiceProvider rootServices, Guid storeId)
    {
        var scope = rootServices.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>()
            .SetCurrent(IdentityLookupScope.ForStore(storeId));
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Host = new HostString("storefront.example.com");
        return context;
    }

    [Fact]
    public async Task Tests1To8And11To14_StoreProtectRetrieveTamperWrongPurposeRenewRemoveExpiryLegacyAndConcurrency()
    {
        await using var factory = CreateProductionFactory();
        var (storeId, slug, userId, email) = await SeedStoreAndCustomerAsync(factory, "sec06");

        try
        {
            var ticketStore = (SqlSessionTicketStore)factory.Services.GetRequiredService<ITicketStore>();
            var dpProvider = factory.Services.GetRequiredService<IDataProtectionProvider>();
            var ticket = CreateRichTicket(userId, storeId, email);

            // Test 1: Store / Retrieve Round Trip
            var httpCtx = CreateScopedHttpContext(factory.Services, storeId);
            var key = await ticketStore.StoreAsync(ticket, httpCtx, CancellationToken.None);
            Assert.False(string.IsNullOrWhiteSpace(key));

            var retrievedWithHttpContext = await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None);
            Assert.NotNull(retrievedWithHttpContext);
            var wrongPortalCtx = CreateScopedHttpContext(factory.Services, storeId);
            wrongPortalCtx.Request.Host = new HostString("merchant.example.com");
            Assert.Null(await ticketStore.RetrieveAsync(key, wrongPortalCtx, CancellationToken.None));

            var retrieved = await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None);
            Assert.NotNull(retrieved);
            Assert.Equal(IdentityConstants.ApplicationScheme, retrieved!.AuthenticationScheme);
            Assert.Equal(userId.ToString(), retrieved.Principal.FindFirstValue(ClaimTypes.NameIdentifier));
            Assert.Equal(email, retrieved.Principal.FindFirstValue(ClaimTypes.Email));
            Assert.Equal(nameof(AppRole.Customer), retrieved.Principal.FindFirstValue(ClaimTypes.Role));
            Assert.Equal(storeId.ToString(), retrieved.Principal.FindFirstValue("store_id"));
            Assert.Equal("true", retrieved.Principal.FindFirstValue("mfa_enrolled"));
            Assert.Equal("mfa", retrieved.Principal.FindFirstValue("amr"));
            Assert.Equal(_userStamps[userId], retrieved.Principal.FindFirstValue("AspNet.Identity.SecurityStamp"));
            Assert.Equal("custom_val", retrieved.Properties.Items["custom_prop"]);
            Assert.NotNull(retrieved.Properties.IssuedUtc);
            Assert.NotNull(retrieved.Properties.ExpiresUtc);
            Assert.True(retrieved.Properties.Items.ContainsKey(SqlSessionTicketStore.AbsoluteExpirationPropertyKey));

            // Test 2: Stored Payload Is Protected (NOT plaintext TicketSerializer output)
            byte[] storedBytes;
            await using (var db = _fixture.CreateDbContext())
            {
                var row = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key);
                storedBytes = row.Value;
            }

            var plaintextBytes = TicketSerializer.Default.Serialize(retrieved);
            Assert.NotEqual(plaintextBytes, storedBytes);
            Assert.Null(TicketSerializer.Default.Deserialize(storedBytes));

            // Test 4: Wrong Purpose cannot Unprotect storedBytes
            var wrongProtector = dpProvider.CreateProtector("RetailFlow.Api.Auth.WrongPurpose.v1");
            Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => wrongProtector.Unprotect(storedBytes));

            // Test 5: Missing / Unavailable Key (isolated ephemeral key ring) cannot Unprotect storedBytes
            var isolatedServices = new ServiceCollection();
            isolatedServices.AddDataProtection().UseEphemeralDataProtectionProvider();
            await using (var isolatedSp = isolatedServices.BuildServiceProvider())
            {
                var foreignProtector = isolatedSp.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("RetailFlow.Api.Auth.SqlSessionTicketStore.v1");
                Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => foreignProtector.Unprotect(storedBytes));
            }

            // Test 6: RenewAsync updates ticket, preserves Key/Properties, and stores PROTECTED payload
            retrieved.Properties.Items["renewed_marker"] = "yes";
            await ticketStore.RenewAsync(key, retrieved, httpCtx, CancellationToken.None);
            var afterRenew = await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None);
            Assert.NotNull(afterRenew);
            Assert.Equal("yes", afterRenew!.Properties.Items["renewed_marker"]);

            byte[] renewedStoredBytes;
            await using (var db = _fixture.CreateDbContext())
            {
                renewedStoredBytes = (await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == key)).Value;
            }
            Assert.Null(TicketSerializer.Default.Deserialize(renewedStoredBytes));

            // Test 3 & 11: Payload Tampering -> RetrieveAsync returns null (fail closed)
            var tampered = (byte[])renewedStoredBytes.Clone();
            tampered[^1] ^= 0xFF;
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets
                    .Where(t => t.Key == key)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, tampered));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Test 12: Legacy Plaintext Payload -> rejected (no plaintext fallback!)
            await using (var db = _fixture.CreateDbContext())
            {
                await db.SessionTickets
                    .Where(t => t.Key == key)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, plaintextBytes));
            }
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Test 7 & 14: RemoveAsync revokes session and RetrieveAsync returns null
            await ticketStore.RemoveAsync(key);
            Assert.Null(await ticketStore.RetrieveAsync(key, httpCtx, CancellationToken.None));

            // Test 8: Expired row returns null
            var expiredKey = Guid.NewGuid().ToString("N");
            await using (var db = _fixture.CreateDbContext())
            {
                db.SessionTickets.Add(SessionTicket.Create(
                    expiredKey,
                    userId,
                    storeId,
                    renewedStoredBytes,
                    DateTimeOffset.UtcNow.AddMinutes(-5),
                    DateTimeOffset.UtcNow.AddMinutes(-10),
                    DateTimeOffset.UtcNow.AddHours(-1),
                    DateTimeOffset.UtcNow.AddMinutes(-5)));
                await db.SaveChangesAsync();
            }
            Assert.Null(await ticketStore.RetrieveAsync(expiredKey, httpCtx, CancellationToken.None));

            // Test 13: Browser Cookie is Data-Protected and NOT equal to SessionTickets.Key
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://storefront.example.com"),
                HandleCookies = true,
                AllowAutoRedirect = false
            });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            var httpEmail = $"http-{Guid.NewGuid():N}@retailflow.test";
            using var regResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/register",
                new RegisterCustomerCommand(httpEmail, "HTTP User", "Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeId, httpEmail);

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/auth/login",
                new LoginCommand(httpEmail, "Sec06Passphrase!2026"));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var httpUserId = (await loginResp.Content.ReadFromJsonAsync<AuthenticatedUserDto>())!.UserId;

            var setCookie = loginResp.Headers.GetValues("Set-Cookie")
                .First(h => h.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal));
            var cookieVal = setCookie.Split(';', 2)[0]["__Host-RetailFlow.Session=".Length..];

            await using (var db = _fixture.CreateDbContext())
            {
                var dbTicket = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.UserId == httpUserId);
                Assert.NotEqual(dbTicket.Key, cookieVal);
                Assert.Null(TicketSerializer.Default.Deserialize(dbTicket.Value));
            }
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task Tests9And10_MultiInstanceCompatibility_AppDiscriminatorIsolation_And_KeyRotation()
    {
        var certSettings = new Dictionary<string, string?>();
        TestDataProtectionCertHelper.ApplyTestCertificate(certSettings);

        await using var instanceA = CreateProductionFactory(certSettings);
        await using var instanceB = CreateProductionFactory(certSettings);
        await using var wrongAppInstance = CreateProductionFactory(certSettings, applicationNameOverride: "OtherApp");

        var (storeId, _, userId, email) = await SeedStoreAndCustomerAsync(instanceA, "sec06-mi");

        try
        {
            var storeA = (SqlSessionTicketStore)instanceA.Services.GetRequiredService<ITicketStore>();
            var storeB = (SqlSessionTicketStore)instanceB.Services.GetRequiredService<ITicketStore>();
            var storeWrongApp = (SqlSessionTicketStore)wrongAppInstance.Services.GetRequiredService<ITicketStore>();

            var ctxA = CreateScopedHttpContext(instanceA.Services, storeId);
            var ticket = CreateRichTicket(userId, storeId, email);

            // Instance A stores protected ticket
            var key = await storeA.StoreAsync(ticket, ctxA, CancellationToken.None);

            var ctxB = CreateScopedHttpContext(instanceB.Services, storeId);
            var ctxWrongApp = CreateScopedHttpContext(wrongAppInstance.Services, storeId);

            // Test 9a: Instance B (same KeyRing + Cert + ApplicationName) retrieves successfully
            var retrievedByB = await storeB.RetrieveAsync(key, ctxB, CancellationToken.None);
            Assert.NotNull(retrievedByB);
            Assert.Equal(email, retrievedByB!.Principal.FindFirstValue(ClaimTypes.Email));

            // Test 9b: Different ApplicationName fails to unprotect (returns null)
            Assert.Null(await storeWrongApp.RetrieveAsync(key, ctxWrongApp, CancellationToken.None));

            // Test 10: Key Rotation — create a new active key in the shared KeyManager
            var keyManager = instanceA.Services.GetRequiredService<IKeyManager>();
            var now = DateTimeOffset.UtcNow;
            var newKey = keyManager.CreateNewKey(now.AddSeconds(-1), now.AddDays(90));
            Assert.NotNull(newKey);

            // Old ticket encrypted with previous key MUST still decrypt while previous key is in KeyRing
            var retrievedAfterRotation = await storeB.RetrieveAsync(key, ctxB, CancellationToken.None);
            Assert.NotNull(retrievedAfterRotation);
        }
        finally
        {
            await CleanupAsync(storeId, userId);
        }
    }

    [Fact]
    public async Task Test15_CrossSessionPayloadSubstitution_CopyingProtectedValueFromAToB_IsRejected()
    {
        await using var factory = CreateProductionFactory();
        var (storeIdA, _, userIdA, emailA) = await SeedStoreAndCustomerAsync(factory, "sec06-sub-a");
        var (storeIdB, _, userIdB, emailB) = await SeedStoreAndCustomerAsync(factory, "sec06-sub-b");

        try
        {
            var ticketStore = (SqlSessionTicketStore)factory.Services.GetRequiredService<ITicketStore>();

            var ctxA = CreateScopedHttpContext(factory.Services, storeIdA);
            var ctxB = CreateScopedHttpContext(factory.Services, storeIdB);

            var ticketA = CreateRichTicket(userIdA, storeIdA, emailA);
            var ticketB = CreateRichTicket(userIdB, storeIdB, emailB);

            var keyA = await ticketStore.StoreAsync(ticketA, ctxA, CancellationToken.None);
            var keyB = await ticketStore.StoreAsync(ticketB, ctxB, CancellationToken.None);

            // Copy Session A's protected Value into Session B's row (without changing B's Key)
            await using (var db = _fixture.CreateDbContext())
            {
                var rowA = await db.SessionTickets.AsNoTracking().SingleAsync(t => t.Key == keyA);
                await db.SessionTickets
                    .Where(t => t.Key == keyB)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, rowA.Value));
            }

            // RetrieveAsync(keyB) MUST reject the substituted payload and return null (never User A's identity)
            var substituted = await ticketStore.RetrieveAsync(keyB, ctxB, CancellationToken.None);
            Assert.Null(substituted);
        }
        finally
        {
            await CleanupAsync(storeIdA, userIdA);
            await CleanupAsync(storeIdB, userIdB);
        }
    }
}
