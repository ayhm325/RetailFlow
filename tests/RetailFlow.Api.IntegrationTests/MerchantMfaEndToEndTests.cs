using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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

    private WebApplicationFactory<Program> CreateProductionFactory() =>
        CreateFactory(Environments.Production, requireMerchantMfa: true);

    private WebApplicationFactory<Program> CreateFactory(string environmentName, bool requireMerchantMfa)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environmentName);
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
                    ["PlatformSecurity:RequireMerchantMfa"] = requireMerchantMfa ? "true" : "false",
                    ["RateLimiting:AuthPermitLimit"] = "500"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                cfg.AddInMemoryCollection(values);
            });
            TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
            TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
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
            IdentityCategory = IdentityCategory.StoreManager,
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
        await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(
            scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>(),
            storeId,
            merchantId);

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
            client.DefaultRequestHeaders.Add("Origin", "https://retail.example.com");

            // 1. Login without MFA -> receives mfaChallengeType=enrollment, NO SessionTicket created, /me and /merchant/* return 401
            using var loginResp = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/auth/login", new LoginCommand(merchantEmail, password));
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

            // Cross-store merchant access still returns 403 membership_forbidden (Stage 2)
            using var crossTenantOrders = await client.GetAsync($"/api/stores/{otherSlug}/merchant/orders");
            Assert.Equal(HttpStatusCode.Forbidden, crossTenantOrders.StatusCode);
            var crossOrdersBody = await crossTenantOrders.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("membership_forbidden", crossOrdersBody.GetProperty("code").GetString());

            // 5. Logout clears SessionTicket
            using var logoutResp = await client.PostAsync($"/api/stores/{slug}/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }

            // 6. Login again with enrolled MFA -> verification challenge (no session until verified)
            using var login2 = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/auth/login", new LoginCommand(merchantEmail, password));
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
            await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/auth/login", new LoginCommand(merchantEmail, password));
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
            await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/auth/login", new LoginCommand(merchantEmail, password));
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

    [Fact]
    public async Task MerchantMfa_PreAuthEndpoints_EnforceStrictSameOriginCsrf_AndPreserveChallengeState()
    {
        await using var factory = CreateProductionFactory();
        const string password = "MerchStrong!Pass2026";
        var (storeId, slug, merchantId, merchantEmail, _, _) = await SeedStoreAndUsersAsync(factory, password);

        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = true
            });

            // Establish an enrollment challenge and seed an initial pending authenticator key.
            using var loginReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/auth/login")
            {
                Content = JsonContent.Create(new LoginCommand(merchantEmail, password))
            };
            loginReq.Headers.Add("X-CSRF", "1");
            loginReq.Headers.Add("Origin", "https://retail.example.com");
            loginReq.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var loginResp = await client.SendAsync(loginReq);
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // Safe GET /mfa/challenge remains read-only and succeeds without X-CSRF.
            using var getChallengeResp = await client.GetAsync($"/api/stores/{slug}/auth/mfa/challenge");
            Assert.Equal(HttpStatusCode.OK, getChallengeResp.StatusCode);

            // Legitimate same-origin setup succeeds (with X-CSRF + Origin + Sec-Fetch-Site: same-origin).
            using var initSetupReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/enroll/setup");
            initSetupReq.Headers.Add("X-CSRF", "1");
            initSetupReq.Headers.Add("Origin", "https://retail.example.com");
            initSetupReq.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var initSetupResp = await client.SendAsync(initSetupReq);
            Assert.Equal(HttpStatusCode.OK, initSetupResp.StatusCode);
            var initSetupDto = await initSetupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            Assert.NotNull(initSetupDto);
            var secret = ExtractSecretFromUri(initSetupDto.AuthenticatorUri);

            string? initialProtectedKey;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                initialProtectedKey = await db.Users
                    .Where(u => u.Id == merchantId)
                    .Select(u => u.ProtectedPendingAuthenticatorKey)
                    .SingleAsync();
                Assert.False(string.IsNullOrWhiteSpace(initialProtectedKey));
            }

            // Negative CSRF scenarios across all 4 unsafe pre-auth MFA endpoints.
            var validCode = ComputeTotp(secret, DateTimeOffset.UtcNow);
            Func<HttpRequestMessage>[] buildRequests =
            [
                () => new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/enroll/setup"),
                () => new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/enroll/verify")
                {
                    Content = JsonContent.Create(new EnableTwoFactorCommand(validCode))
                },
                () => new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/verify")
                {
                    Content = JsonContent.Create(new VerifyMfaChallengeCommand(TwoFactorCode: validCode))
                },
                () => new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/cancel")
            ];

            (string Name, Action<HttpRequestMessage> ApplyHeaders)[] negativeCases =
            [
                ("MissingXCsrf", req =>
                {
                    req.Headers.Add("Origin", "https://retail.example.com");
                    req.Headers.Add("Sec-Fetch-Site", "same-origin");
                }),
                ("ForeignOrigin", req =>
                {
                    req.Headers.Add("X-CSRF", "1");
                    req.Headers.Add("Origin", "https://evil.example");
                }),
                ("OpaqueNullOrigin", req =>
                {
                    req.Headers.Add("X-CSRF", "1");
                    req.Headers.Add("Origin", "null");
                }),
                ("SameSiteSiblingSubdomain", req =>
                {
                    req.Headers.Add("X-CSRF", "1");
                    req.Headers.Add("Origin", "https://blog.example.com");
                    req.Headers.Add("Sec-Fetch-Site", "same-site");
                }),
                ("CrossSiteFetchMetadata", req =>
                {
                    req.Headers.Add("X-CSRF", "1");
                    req.Headers.Add("Sec-Fetch-Site", "cross-site");
                }),
                ("MissingOriginRefererAndFetchMetadata", req =>
                {
                    req.Headers.Add("X-CSRF", "1");
                })
            ];

            foreach (var (caseName, applyHeaders) in negativeCases)
            {
                foreach (var buildReq in buildRequests)
                {
                    using var req = buildReq();
                    applyHeaders(req);
                    using var resp = await client.SendAsync(req);
                    Assert.True(
                        resp.StatusCode == HttpStatusCode.Forbidden,
                        $"Expected 403 Forbidden for {caseName} on {req.RequestUri}, got {(int)resp.StatusCode} {resp.StatusCode}.");
                }
            }

            // Rejected /mfa/cancel and /mfa/enroll/setup must NOT consume the challenge, replace the pending key, or create a session.
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                var challenge = await db.MfaChallenges.SingleAsync(c => c.UserId == merchantId);
                Assert.Null(challenge.ConsumedAtUtc);

                var currentProtectedKey = await db.Users
                    .Where(u => u.Id == merchantId)
                    .Select(u => u.ProtectedPendingAuthenticatorKey)
                    .SingleAsync();
                Assert.Equal(initialProtectedKey, currentProtectedKey);
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }

            // Scenario 7: Missing Sec-Fetch-Site with valid same-origin Origin fallback succeeds.
            using var fallbackVerifyReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/enroll/verify")
            {
                Content = JsonContent.Create(new EnableTwoFactorCommand(validCode))
            };
            fallbackVerifyReq.Headers.Add("X-CSRF", "1");
            fallbackVerifyReq.Headers.Add("Origin", "https://retail.example.com");
            using var fallbackVerifyResp = await client.SendAsync(fallbackVerifyReq);
            Assert.Equal(HttpStatusCode.OK, fallbackVerifyResp.StatusCode);

            // Logout and start verification challenge, then test invalid/absent cookie with valid CSRF headers -> 401 MFA_CHALLENGE_INVALID.
            using var logoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/logout");
            logoutReq.Headers.Add("X-CSRF", "1");
            logoutReq.Headers.Add("Origin", "https://retail.example.com");
            await client.SendAsync(logoutReq);

            using var noCookieClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = false
            });
            using var noCookieReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/verify")
            {
                Content = JsonContent.Create(new VerifyMfaChallengeCommand(TwoFactorCode: "123456"))
            };
            noCookieReq.Headers.Add("X-CSRF", "1");
            noCookieReq.Headers.Add("Origin", "https://retail.example.com");
            noCookieReq.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var noCookieResp = await noCookieClient.SendAsync(noCookieReq);
            Assert.Equal(HttpStatusCode.Unauthorized, noCookieResp.StatusCode);
            var noCookieJson = await noCookieResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("MFA_CHALLENGE_INVALID", noCookieJson.GetProperty("code").GetString());

            // Legitimate verification challenge + cancel with valid CSRF headers succeeds (204) and consumes challenge.
            using var login2Req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/auth/login")
            {
                Content = JsonContent.Create(new LoginCommand(merchantEmail, password))
            };
            login2Req.Headers.Add("X-CSRF", "1");
            login2Req.Headers.Add("Origin", "https://retail.example.com");
            login2Req.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var login2Resp = await client.SendAsync(login2Req);
            Assert.Equal(HttpStatusCode.OK, login2Resp.StatusCode);

            // Unrelated unauthenticated unsafe endpoint (/auth/login) without Origin/Sec-Fetch-Site/X-CSRF
            // must NOT be blocked with 403 CSRF solely because __Host-RetailFlow.MfaChallenge is in the cookie jar.
            using var reloginWithoutOriginReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/auth/login")
            {
                Content = JsonContent.Create(new LoginCommand(merchantEmail, password))
            };
            using var reloginWithoutOriginResp = await client.SendAsync(reloginWithoutOriginReq);
            Assert.Equal(HttpStatusCode.OK, reloginWithoutOriginResp.StatusCode);

            using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/auth/mfa/cancel");
            cancelReq.Headers.Add("X-CSRF", "1");
            cancelReq.Headers.Add("Origin", "https://retail.example.com");
            cancelReq.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var cancelResp = await client.SendAsync(cancelReq);
            Assert.Equal(HttpStatusCode.NoContent, cancelResp.StatusCode);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                var challenges = await db.MfaChallenges.Where(c => c.UserId == merchantId).ToListAsync();
                Assert.All(challenges, c => Assert.NotNull(c.ConsumedAtUtc));
                Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    private static async Task<string> IssueRealSessionCookieAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        Guid userId,
        bool includeAmrMfa)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.NotNull(user);

        var principalFactory = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<RetailFlowIdentityUser>>();
        var principal = await principalFactory.CreateAsync(user);
        if (includeAmrMfa && principal.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(new Claim("amr", "mfa"));
        }

        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("retail.example.com");

        var authService = scope.ServiceProvider.GetRequiredService<IAuthenticationService>();
        await authService.SignInAsync(
            httpContext,
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = true });

        var setCookie = httpContext.Response.Headers.SetCookie
            .FirstOrDefault(v => v is not null && v.StartsWith("__Host-RetailFlow.Session=", StringComparison.Ordinal));
        Assert.False(string.IsNullOrWhiteSpace(setCookie));

        return setCookie.Split(';', 2)[0];
    }

    private static async Task EnableMerchantMfaInDbAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        Guid merchantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var user = await userManager.FindByIdAsync(merchantId.ToString());
        Assert.NotNull(user);

        var setKey = await userManager.SetAuthenticationTokenAsync(
            user,
            "[AspNetUserStore]",
            "AuthenticatorKey",
            TotpCryptoHelper.GenerateBase32Secret());
        Assert.True(setKey.Succeeded);
        Assert.True((await userManager.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        Assert.True((await userManager.UpdateAsync(user)).Succeeded);
    }

    [Fact]
    public async Task TestA_MerchantOwner_Enrolled_WithoutAmrMfa_IsRejected_WhenRequireMerchantMfaTrue()
    {
        await using var factory = CreateProductionFactory();
        var (storeId, slug, merchantId, _, _, _) = await SeedStoreAndUsersAsync(factory, "MerchStrong!Pass2026");

        try
        {
            await EnableMerchantMfaInDbAsync(factory, storeId, merchantId);
            var cookieHeader = await IssueRealSessionCookieAsync(factory, storeId, merchantId, includeAmrMfa: false);

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = false
            });
            using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/auth/me");
            req.Headers.Add("Cookie", cookieHeader);
            using var resp = await client.SendAsync(req);

            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);

            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.False(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task TestB_MerchantOwner_WithAmrMfa_IsAccepted_WhenRequireMerchantMfaTrue()
    {
        await using var factory = CreateProductionFactory();
        var (storeId, slug, merchantId, _, _, _) = await SeedStoreAndUsersAsync(factory, "MerchStrong!Pass2026");

        try
        {
            await EnableMerchantMfaInDbAsync(factory, storeId, merchantId);
            var cookieHeader = await IssueRealSessionCookieAsync(factory, storeId, merchantId, includeAmrMfa: true);

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = false
            });

            using var meReq = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/auth/me");
            meReq.Headers.Add("Cookie", cookieHeader);
            using var meResp = await client.SendAsync(meReq);
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);

            using var ordersReq = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/merchant/orders");
            ordersReq.Headers.Add("Cookie", cookieHeader);
            using var ordersResp = await client.SendAsync(ordersReq);
            Assert.Equal(HttpStatusCode.OK, ordersResp.StatusCode);

            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task TestC_Customer_WithoutAmrMfa_IsAccepted_WhenRequireMerchantMfaTrue()
    {
        await using var factory = CreateProductionFactory();
        var (storeId, slug, _, _, customerId, _) = await SeedStoreAndUsersAsync(factory, "CustStrong!Pass2026");

        try
        {
            var cookieHeader = await IssueRealSessionCookieAsync(factory, storeId, customerId, includeAmrMfa: false);

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = false
            });
            using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/auth/me");
            req.Headers.Add("Cookie", cookieHeader);
            using var resp = await client.SendAsync(req);

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await db.SessionTickets.AnyAsync(t => t.UserId == customerId));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task TestD_MerchantOwner_Enrolled_WithoutAmrMfa_IsAccepted_WhenRequireMerchantMfaFalse()
    {
        await using var factory = CreateFactory(Environments.Development, requireMerchantMfa: false);
        var (storeId, slug, merchantId, _, _, _) = await SeedStoreAndUsersAsync(factory, "MerchStrong!Pass2026");

        try
        {
            await EnableMerchantMfaInDbAsync(factory, storeId, merchantId);
            var cookieHeader = await IssueRealSessionCookieAsync(factory, storeId, merchantId, includeAmrMfa: false);

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://retail.example.com"),
                HandleCookies = false
            });
            using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/stores/{slug}/auth/me");
            req.Headers.Add("Cookie", cookieHeader);
            using var resp = await client.SendAsync(req);

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            Assert.True(await db.SessionTickets.AnyAsync(t => t.UserId == merchantId));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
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
