using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// SEC-03: Authentication Account Enumeration Hardening tests.
/// Verifies that unknown, wrong-password, locked, and inactive accounts produce
/// externally indistinguishable 401 responses while preserving MFA challenge,
/// PlatformAdmin MFA enrollment, lockout enforcement, and successful sign-in.
/// </summary>
public sealed class AuthAccountEnumerationHardeningTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private sealed class NotCompromisedPasswordChecker : ICompromisedPasswordChecker
    {
        public Task<CompromisedPasswordCheckOutcome> CheckAsync(
            string normalizedPassword,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(CompromisedPasswordCheckOutcome.NotCompromised);
    }


    private readonly CatalogSqlTestFixture _fixture;

    public AuthAccountEnumerationHardeningTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateProductionFactory(bool requireAdminMfa = true)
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
                        ["PlatformSecurity:RequireAdminMfa"] = requireAdminMfa ? "true" : "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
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
                    // This suite verifies account enumeration and MFA behavior, not the external HIBP contract.
                    // Keep it deterministic; HIBP availability/failure behavior is covered by D02HibpEndToEndTests.
                    services.RemoveAll<ICompromisedPasswordChecker>();
                    services.AddSingleton<ICompromisedPasswordChecker, NotCompromisedPasswordChecker>();
                });
            });
    }

    private static HttpClient CreateClient(
        WebApplicationFactory<Program> factory,
        RetailFlow.Api.Auth.PortalKind portal = RetailFlow.Api.Auth.PortalKind.Storefront)
    {
        var client = TestPortalOriginsHelper.CreatePortalClient(
            factory,
            portal,
            new WebApplicationFactoryClientOptions
            {
                HandleCookies = true,
                AllowAutoRedirect = false
            });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        return client;
    }

    private async Task<Store> SeedActiveStoreAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(
            Guid.NewGuid(),
            $"{prefix} Store",
            $"{prefix}-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    private async Task<(Guid UserId, string Email)> SeedUserAsync(
        WebApplicationFactory<Program> factory,
        Guid? storeId,
        string roleName,
        string password,
        bool isActive = true)
    {
        var userId = Guid.NewGuid();
        var email = $"{roleName.ToLowerInvariant()}-{userId:N}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(storeId.HasValue
            ? IdentityLookupScope.ForStore(storeId.Value)
            : IdentityLookupScope.ForSystemProvisioning());

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var roleId = roleName switch
            {
                IdentityRoleNames.PlatformAdmin => RetailFlowIdentityRole.PlatformAdminRoleId,
                IdentityRoleNames.MerchantOwner => RetailFlowIdentityRole.MerchantOwnerRoleId,
                _ => RetailFlowIdentityRole.CustomerRoleId
            };
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = roleId,
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = $"{roleName} User",
            StoreId = storeId,
            IdentityCategory = roleName switch
            {
                IdentityRoleNames.PlatformAdmin => IdentityCategory.PlatformAdmin,
                IdentityRoleNames.MerchantOwner => IdentityCategory.StoreManager,
                _ => IdentityCategory.Customer
            },
            IsActive = isActive,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, roleName)).Succeeded);
        return (userId, email);
    }

    private async Task CleanupUsersAsync(params Guid[] userIds)
    {
        var validIds = userIds.Where(id => id != Guid.Empty).ToArray();
        if (validIds.Length == 0)
        {
            return;
        }

        await using var db = _fixture.CreateDbContext();
        await db.SessionTickets.Where(t => validIds.Contains(t.UserId)).ExecuteDeleteAsync();
        await db.Users.Where(u => validIds.Contains(u.Id)).ExecuteDeleteAsync();
    }

    private static async Task<(HttpStatusCode Status, ProblemDetails Problem, string NormalizedBody, bool HasSessionCookie)> CaptureFailureAsync(
        HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        var problem = JsonSerializer.Deserialize<ProblemDetails>(raw, JsonOptions)!;
        using var doc = JsonDocument.Parse(raw);
        var normalizedProps = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (string.Equals(prop.Name, "traceId", StringComparison.Ordinal))
            {
                continue;
            }

            normalizedProps[prop.Name] = prop.Value.GetRawText();
        }

        var normalizedBody = JsonSerializer.Serialize(normalizedProps);
        var hasSessionCookie = response.Headers.TryGetValues("Set-Cookie", out var cookies) &&
            cookies.Any(c => c.Contains("__Host-RetailFlow.Session", StringComparison.Ordinal));

        return (response.StatusCode, problem, normalizedBody, hasSessionCookie);
    }

    private static void AssertEquivalentGeneric401(
        (HttpStatusCode Status, ProblemDetails Problem, string NormalizedBody, bool HasSessionCookie) baseline,
        (HttpStatusCode Status, ProblemDetails Problem, string NormalizedBody, bool HasSessionCookie) actual,
        string scenarioName)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, actual.Status);
        Assert.Equal(baseline.Status, actual.Status);
        Assert.Equal(baseline.Problem.Title, actual.Problem.Title);
        Assert.Equal(baseline.Problem.Detail, actual.Problem.Detail);
        Assert.Equal(baseline.Problem.Status, actual.Problem.Status);
        Assert.Equal(baseline.NormalizedBody, actual.NormalizedBody);
        Assert.False(actual.HasSessionCookie, $"{scenarioName} must not issue a session cookie.");
        Assert.DoesNotContain("locked", actual.NormalizedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("inactive", actual.NormalizedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("two-factor", actual.NormalizedBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StoreLogin_PreAuthFailureStates_AreExternallyIndistinguishable_WhileLockoutAndSuccessHold()
    {
        await using var factory = CreateProductionFactory();
        var store = await SeedActiveStoreAsync("enum-store");
        const string validPass = "Str0ngPassphrase!2026";
        const string wrongPass = "Wr0ngPassphrase!2026";

        var (activeId, activeEmail) = await SeedUserAsync(factory, store.Id, IdentityRoleNames.Customer, validPass, isActive: true);
        var (lockedId, lockedEmail) = await SeedUserAsync(factory, store.Id, IdentityRoleNames.Customer, validPass, isActive: true);
        var (inactiveId, inactiveEmail) = await SeedUserAsync(factory, store.Id, IdentityRoleNames.Customer, validPass, isActive: false);
        var (merchantId, merchantEmail) = await SeedUserAsync(factory, store.Id, IdentityRoleNames.MerchantOwner, validPass, isActive: true);

        try
        {
            using var client = CreateClient(factory);
            var loginUrl = $"/api/stores/{store.Slug}/auth/login";

            // Scenario A: Unknown User
            using var unknownResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand($"nobody-{Guid.NewGuid():N}@retailflow.test", wrongPass));
            var baseline = await CaptureFailureAsync(unknownResp);
            Assert.Equal(HttpStatusCode.Unauthorized, baseline.Status);
            Assert.Equal("Invalid credentials", baseline.Problem.Title);
            Assert.Equal("Email or password is invalid.", baseline.Problem.Detail);
            Assert.False(baseline.HasSessionCookie);

            // Scenario B: Existing User + Wrong Password
            using var wrongResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(activeEmail, wrongPass));
            AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(wrongResp), "WrongPassword");

            // Scenario C: Locked Account (trigger 5 failed attempts, then test both wrong & valid passwords)
            for (var i = 0; i < 5; i++)
            {
                using var attemptResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(lockedEmail, wrongPass));
                AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(attemptResp), $"LockoutAttempt-{i + 1}");
            }

            // Valid password during lockout MUST still fail with identical generic 401 (no session issued)
            using var lockedValidPassResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(lockedEmail, validPass));
            AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(lockedValidPassResp), "LockedValidPassword");

            await using (var db = _fixture.CreateDbContext())
            {
                var lockedDbUser = await db.Users.AsNoTracking().SingleAsync(u => u.Id == lockedId);
                Assert.NotNull(lockedDbUser.LockoutEnd);
                Assert.True(lockedDbUser.LockoutEnd > DateTimeOffset.UtcNow);
            }

            // Scenario D: Inactive Account (with valid password)
            using var inactiveResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(inactiveEmail, validPass));
            AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(inactiveResp), "InactiveAccount");

            // Scenario G: Successful Authentication (Customer & MerchantOwner)
            using var customerOk = await client.PostAsJsonAsync(loginUrl, new LoginCommand(activeEmail, validPass));
            Assert.Equal(HttpStatusCode.OK, customerOk.StatusCode);

            using var merchantClient = CreateClient(factory, RetailFlow.Api.Auth.PortalKind.Merchant);
            using var merchantOk = await merchantClient.PostAsJsonAsync($"/api/stores/{store.Slug}/merchant/auth/login", new LoginCommand(merchantEmail, validPass));
            Assert.Equal(HttpStatusCode.OK, merchantOk.StatusCode);
        }
        finally
        {
            await CleanupUsersAsync(activeId, lockedId, inactiveId, merchantId);
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task PlatformAdminLogin_PreAuthFailuresAreGeneric401_WhileMfaEnrollmentAndMfaChallengeRemainIntact()
    {
        await using var factory = CreateProductionFactory(requireAdminMfa: true);
        const string validPass = "Adm1nPassphrase!2026";
        const string wrongPass = "Wr0ngAdm1nPass!2026";

        var (adminId, adminEmail) = await SeedUserAsync(factory, null, IdentityRoleNames.PlatformAdmin, validPass, isActive: true);
        var (inactiveAdminId, inactiveAdminEmail) = await SeedUserAsync(factory, null, IdentityRoleNames.PlatformAdmin, validPass, isActive: false);

        try
        {
            using var client = CreateClient(factory, RetailFlow.Api.Auth.PortalKind.Platform);
            const string loginUrl = "/api/platform/auth/login";

            // Scenario A: Unknown PlatformAdmin
            using var unknownResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand($"noadmin-{Guid.NewGuid():N}@retailflow.test", wrongPass));
            var baseline = await CaptureFailureAsync(unknownResp);
            Assert.Equal(HttpStatusCode.Unauthorized, baseline.Status);
            Assert.Equal("Invalid credentials", baseline.Problem.Title);

            // Scenario B: Wrong Password
            using var wrongResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(adminEmail, wrongPass));
            AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(wrongResp), "PlatformWrongPassword");

            // Scenario D: Inactive PlatformAdmin with valid password
            using var inactiveResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(inactiveAdminEmail, validPass));
            AssertEquivalentGeneric401(baseline, await CaptureFailureAsync(inactiveResp), "PlatformInactive");

            // Reset failed attempts on active admin before testing MFA Enrollment + Challenge
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>().SetCurrent(IdentityLookupScope.ForPlatform());
                var um = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
                var u = await um.FindByIdAsync(adminId.ToString());
                await um.ResetAccessFailedCountAsync(u!);
            }

            // Scenario F: PlatformAdmin MFA Enrollment Required after valid password
            using var enrollResp = await client.PostAsJsonAsync(loginUrl, new LoginCommand(adminEmail, validPass));
            Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
            var enrollDto = await enrollResp.Content.ReadFromJsonAsync<AuthenticatedUserDto>(JsonOptions);
            Assert.NotNull(enrollDto);
            Assert.True(enrollDto!.MfaRequiredForPlatformAccess);

            // Enroll TOTP
            using var setupResp = await client.PostAsJsonAsync("/api/platform/auth/2fa/setup", new BeginTwoFactorSetupCommand(validPass));
            Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
            var setup = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>(JsonOptions);
            var secret = HttpUtility.ParseQueryString(new Uri(setup!.AuthenticatorUri).Query)["secret"]!;
            var code = TotpCryptoHelper.ComputeTotpForTime(secret, DateTimeOffset.UtcNow).ToString("D6");

            using var enableResp = await client.PostAsJsonAsync("/api/platform/auth/2fa/enable", new EnableTwoFactorCommand(code));
            Assert.Equal(HttpStatusCode.OK, enableResp.StatusCode);
            var recovery = await enableResp.Content.ReadFromJsonAsync<TwoFactorRecoveryCodesDto>(JsonOptions);

            // Scenario E: Valid Password + MFA Required preserves Two-factor challenge
            using var mfaClient = CreateClient(factory, RetailFlow.Api.Auth.PortalKind.Platform);
            using var challengeResp = await mfaClient.PostAsJsonAsync(loginUrl, new LoginCommand(adminEmail, validPass));
            Assert.Equal(HttpStatusCode.Unauthorized, challengeResp.StatusCode);
            var challengeProblem = await challengeResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
            Assert.Equal("Two-factor authentication required", challengeProblem!.Title);

            // Scenario G: Valid Password + Recovery Code succeeds
            using var mfaOk = await mfaClient.PostAsJsonAsync(loginUrl, new LoginCommand(adminEmail, validPass, RecoveryCode: recovery!.RecoveryCodes[0]));
            Assert.Equal(HttpStatusCode.OK, mfaOk.StatusCode);
        }
        finally
        {
            await CleanupUsersAsync(adminId, inactiveAdminId);
        }
    }
}
