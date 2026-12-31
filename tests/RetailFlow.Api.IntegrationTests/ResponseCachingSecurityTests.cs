using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ResponseCachingSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public ResponseCachingSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private static void AssertNoStoreHeader(HttpResponseMessage response)
    {
        Assert.True(
            response.Headers.TryGetValues("Cache-Control", out var rawValues),
            $"Expected Cache-Control header on {(int)response.StatusCode} {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}, but none was present.");

        var cacheControl = response.Headers.CacheControl;
        Assert.NotNull(cacheControl);
        Assert.True(cacheControl!.NoStore, $"Expected Cache-Control: no-store, got '{string.Join(", ", rawValues)}'.");
        Assert.False(cacheControl.Public, $"Conflicting 'public' directive in '{string.Join(", ", rawValues)}'.");
        Assert.False(cacheControl.Private, $"Conflicting 'private' directive in '{string.Join(", ", rawValues)}'.");
        Assert.Null(cacheControl.MaxAge);
        Assert.Null(cacheControl.SharedMaxAge);
    }

    private static void AssertNoUnexpectedNoStore(HttpResponseMessage response)
    {
        if (response.Headers.CacheControl is { } cacheControl)
        {
            Assert.False(
                cacheControl.NoStore,
                $"Did not expect Cache-Control: no-store on public/non-sensitive response {response.RequestMessage?.RequestUri}.");
        }
    }

    private static void AssertHealthCheckBuiltInNoCacheHeaders(HttpResponseMessage response)
    {
        var cacheControl = response.Headers.CacheControl;
        Assert.NotNull(cacheControl);
        Assert.True(cacheControl!.NoStore, "Expected HealthCheckMiddleware default AllowCachingResponses=false to emit no-store.");
        Assert.True(cacheControl.NoCache, "Expected HealthCheckMiddleware default AllowCachingResponses=false to emit no-cache.");
        Assert.Contains(
            response.Headers.Pragma,
            p => string.Equals(p.Name, "no-cache", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(response.Content.Headers.Expires);
    }

    private static HttpRequestMessage WithCsrf(HttpMethod method, string uri, object? body = null)
    {
        var req = new HttpRequestMessage(method, uri);
        req.Headers.Add("X-CSRF", "1");
        if (body is not null)
        {
            req.Content = JsonContent.Create(body);
        }
        return req;
    }

    private sealed class TestTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private WebApplicationFactory<Program> CreateCustomFactory(
        Dictionary<string, string?>? overrides = null,
        string? webRootPath = null,
        TimeProvider? timeProvider = null,
        Action<IServiceCollection>? configureServices = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                if (webRootPath is not null)
                {
                    builder.UseWebRoot(webRootPath);
                }
                if (timeProvider is not null || configureServices is not null)
                {
                    builder.ConfigureServices(services =>
                    {
                        if (timeProvider is not null)
                        {
                            services.AddSingleton(timeProvider);
                        }
                        configureServices?.Invoke(services);
                    });
                }

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    if (overrides is not null)
                    {
                        foreach (var kvp in overrides)
                        {
                            values[kvp.Key] = kvp.Value;
                        }
                    }
                    config.AddInMemoryCollection(values);
                });
            });
    }

    private async Task<(Guid AdminId, string Email)> CreatePlatformAdminAsync(
        WebApplicationFactory<Program> factory,
        string password)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminId = Guid.NewGuid();
        var email = $"cache-admin-{suffix}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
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
            Email = email,
            DisplayName = "Cache Test Admin",
            StoreId = null,
            IdentityCategory = IdentityCategory.PlatformAdmin,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var create = await userManager.CreateAsync(admin, password);
        Assert.True(create.Succeeded, string.Join(";", create.Errors.Select(e => e.Description)));
        var addRole = await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin);
        Assert.True(addRole.Succeeded, string.Join(";", addRole.Errors.Select(e => e.Description)));

        return (adminId, email);
    }

    [Fact]
    public async Task AuthEndpoints_RegisterLoginMe2FaAndRecoveryCodes_ReturnNoStore()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Cache Auth Store", $"cache-auth-{suffix}", StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true, "Amman Pickup", null);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            const string password = "CacheTest-Passphrase-2026!";
            var email = $"cust-{suffix}@retailflow.test";
            var now = DateTimeOffset.UtcNow;
            var timeProvider = new TestTimeProvider(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero));
            await using var factory = CreateCustomFactory(timeProvider: timeProvider);

            // 1. Register (starts anonymous, returns 200 OK without session cookie)
            using var regClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var regResp = await regClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Cache Customer", password));
            Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);
            Assert.False(regResp.Headers.Contains("Set-Cookie"));
            AssertNoStoreHeader(regResp);

            // 2. Duplicate register -> 200 OK non-enumerating on NoStore route
            using var dupClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var dupResp = await dupClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new RegisterCustomerCommand(email, "Cache Customer", password));
            Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
            AssertNoStoreHeader(dupResp);

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, email);

            // 3. Store Login (starts anonymous, issues session cookie + AuthenticatedUserDto)
            using var loginClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var loginResp = await loginClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, password));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            Assert.True(loginResp.Headers.Contains("Set-Cookie"));
            AssertNoStoreHeader(loginResp);

            // 4. Authenticated /auth/me
            using var meResp = await loginClient.GetAsync($"/api/stores/{store.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
            AssertNoStoreHeader(meResp);

            // 5. 2FA Setup -> returns TOTP secret & QR URI
            using var setupReq = WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/auth/2fa/setup",
                new BeginTwoFactorSetupCommand(password));
            using var setupResp = await loginClient.SendAsync(setupReq);
            Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
            AssertNoStoreHeader(setupResp);

            var setupDto = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>(JsonOptions);
            Assert.NotNull(setupDto);

            // Enable 2FA then advance time-step and regenerate recovery codes
            var totpCode = ComputeTotp(setupDto!.SharedKey, timeProvider.GetUtcNow());
            using var enableReq = WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/auth/2fa/enable",
                new EnableTwoFactorCommand(totpCode));
            using var enableResp = await loginClient.SendAsync(enableReq);
            Assert.Equal(HttpStatusCode.OK, enableResp.StatusCode);
            AssertNoStoreHeader(enableResp);

            timeProvider.Advance(TimeSpan.FromSeconds(35));
            var nextTotpCode = ComputeTotp(setupDto.SharedKey, timeProvider.GetUtcNow());

            // 6. Recovery Codes
            using var regenReq = WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/auth/2fa/recovery-codes",
                new RegenerateRecoveryCodesCommand(nextTotpCode));
            using var regenResp = await loginClient.SendAsync(regenReq);
            Assert.Equal(HttpStatusCode.OK, regenResp.StatusCode);
            AssertNoStoreHeader(regenResp);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task PlatformAuth_NormalLoginAndMfaEnrollmentSession_ReturnNoStore()
    {
        const string password = "Platform-Cache-Pass-2026!";

        // Normal platform login (RequireAdminMfa=false)
        await using var normalFactory = CreateCustomFactory();
        var (_, normalEmail) = await CreatePlatformAdminAsync(normalFactory, password);
        using var normalClient = normalFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var loginResp = await normalClient.PostAsJsonAsync(
            "/api/platform/auth/login",
            new LoginCommand(normalEmail, password));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        Assert.True(loginResp.Headers.Contains("Set-Cookie"));
        AssertNoStoreHeader(loginResp);

        // MFA enrollment restricted session (RequireAdminMfa=true)
        await using var mfaFactory = CreateCustomFactory(new Dictionary<string, string?>
        {
            ["PlatformSecurity:RequireAdminMfa"] = "true"
        });
        var (_, mfaEmail) = await CreatePlatformAdminAsync(mfaFactory, password);
        using var mfaClient = mfaFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var mfaLoginResp = await mfaClient.PostAsJsonAsync(
            "/api/platform/auth/login",
            new LoginCommand(mfaEmail, password));
        Assert.Equal(HttpStatusCode.OK, mfaLoginResp.StatusCode);
        Assert.True(mfaLoginResp.Headers.Contains("Set-Cookie"));
        AssertNoStoreHeader(mfaLoginResp);

        using var mfaSetupReq = WithCsrf(
            HttpMethod.Post,
            "/api/platform/auth/2fa/setup",
            new BeginTwoFactorSetupCommand(password));
        using var mfaSetupResp = await mfaClient.SendAsync(mfaSetupReq);
        Assert.Equal(HttpStatusCode.OK, mfaSetupResp.StatusCode);
        AssertNoStoreHeader(mfaSetupResp);
    }

    [Fact]
    public async Task BusinessEndpoints_CartCheckoutOrdersMerchantAndPlatform_ReturnNoStore_AndPreserveETag()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Biz Cache Store", $"biz-cache-{suffix}", StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true, "Amman Pickup", null);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Prod", 10.000m, settings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow);
        var inventory = InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 20, 0);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(inventory);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory();
            const string adminPass = "Platform-Biz-Pass-2026!";
            var (_, adminEmail) = await CreatePlatformAdminAsync(factory, adminPass);

            // Platform Admin login & store management
            using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            using var adminLogin = await adminClient.PostAsJsonAsync(
                "/api/platform/auth/login",
                new LoginCommand(adminEmail, adminPass));
            Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
            AssertNoStoreHeader(adminLogin);

            using var createStoreReq = WithCsrf(
                HttpMethod.Post,
                "/api/platform/stores",
                new CreateStoreCommand("Created Store", $"created-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false, null, null));
            using var createStoreResp = await adminClient.SendAsync(createStoreReq);
            Assert.Equal(HttpStatusCode.Created, createStoreResp.StatusCode);
            AssertNoStoreHeader(createStoreResp);
            var createdStore = await createStoreResp.Content.ReadFromJsonAsync<PlatformStoreDto>(JsonOptions);
            Assert.NotNull(createdStore);

            const string merchantPass = "Merchant-Biz-Pass-2026!";
            var merchantEmail = $"merchant-{suffix}@retailflow.test";
            using var createOwnerReq = WithCsrf(
                HttpMethod.Post,
                $"/api/platform/stores/{store.Id}/merchant-owner",
                new CreateMerchantUserCommand(merchantEmail, "Merchant Owner", merchantPass));
            using var createOwnerResp = await adminClient.SendAsync(createOwnerReq);
            Assert.Equal(HttpStatusCode.Gone, createOwnerResp.StatusCode);
            AssertNoStoreHeader(createOwnerResp);

            await using (var provisionScope = factory.Services.CreateAsyncScope())
            {
                var auth = provisionScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(provisionScope.ServiceProvider,
                    store.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Merchant Owner", merchantPass),
                    CancellationToken.None);
                await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(provisionScope.ServiceProvider, store.Id, merchantEmail);
            }

            // Customer register, confirm, login, Cart (+ ETag), Checkout, Orders
            using var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                custClient,
                store.Slug,
                store.Id,
                $"cust-{suffix}@retailflow.test",
                "Customer",
                "Customer-Biz-Pass-2026!");

            using var getCartResp = await custClient.GetAsync($"/api/stores/{store.Slug}/cart");
            Assert.Equal(HttpStatusCode.OK, getCartResp.StatusCode);
            AssertNoStoreHeader(getCartResp);
            Assert.NotNull(getCartResp.Headers.ETag);

            using var putCartReq = WithCsrf(
                HttpMethod.Put,
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(product.Id, 2));
            putCartReq.Headers.IfMatch.Add(getCartResp.Headers.ETag!);
            using var putCartResp = await custClient.SendAsync(putCartReq);
            Assert.Equal(HttpStatusCode.OK, putCartResp.StatusCode);
            AssertNoStoreHeader(putCartResp);
            Assert.NotNull(putCartResp.Headers.ETag);

            using var checkoutReq = WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/checkout",
                new CheckoutCommand(FulfillmentMode.Pickup, null, null));
            checkoutReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            checkoutReq.Headers.IfMatch.Add(putCartResp.Headers.ETag!);
            using var checkoutResp = await custClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            AssertNoStoreHeader(checkoutResp);
            using var checkoutDoc = await JsonDocument.ParseAsync(await checkoutResp.Content.ReadAsStreamAsync());
            var orderId = checkoutDoc.RootElement.GetProperty("id").GetGuid();

            using var ordersResp = await custClient.GetAsync($"/api/stores/{store.Slug}/orders");
            Assert.Equal(HttpStatusCode.OK, ordersResp.StatusCode);
            AssertNoStoreHeader(ordersResp);

            using var orderDetailResp = await custClient.GetAsync($"/api/stores/{store.Slug}/orders/{orderId}");
            Assert.Equal(HttpStatusCode.OK, orderDetailResp.StatusCode);
            AssertNoStoreHeader(orderDetailResp);

            // Customer 404 on existing route -> NoStore
            using var missingOrderResp = await custClient.GetAsync($"/api/stores/{store.Slug}/orders/{Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.NotFound, missingOrderResp.StatusCode);
            AssertNoStoreHeader(missingOrderResp);

            // Merchant login, orders, inventory (+ ETag)
            using var merchantClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            using var merchantLogin = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/auth/login",
                new LoginCommand(merchantEmail, merchantPass));
            Assert.Equal(HttpStatusCode.OK, merchantLogin.StatusCode);
            AssertNoStoreHeader(merchantLogin);

            using var merchantOrdersResp = await merchantClient.GetAsync($"/api/stores/{store.Slug}/merchant/orders");
            Assert.Equal(HttpStatusCode.OK, merchantOrdersResp.StatusCode);
            AssertNoStoreHeader(merchantOrdersResp);

            using var merchantOrderDetailResp = await merchantClient.GetAsync($"/api/stores/{store.Slug}/merchant/orders/{orderId}");
            Assert.Equal(HttpStatusCode.OK, merchantOrderDetailResp.StatusCode);
            AssertNoStoreHeader(merchantOrderDetailResp);
            Assert.NotNull(merchantOrderDetailResp.Headers.ETag);

            using var catReq = WithCsrf(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/merchant/categories",
                new CreateCategoryCommand("Cat 2", "cat-2", 2, true));
            using var catResp = await merchantClient.SendAsync(catReq);
            Assert.Equal(HttpStatusCode.Created, catResp.StatusCode);
            AssertNoStoreHeader(catResp);

            await _fixture.DeleteStoresAsync(createdStore!.Id);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task EarlyRejections_401_403Csrf_403Tenant_And_429RateLimit_OnCoveredRoutes_ReturnNoStore()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Early A", $"early-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
        var storeB = Store.Create(Guid.NewGuid(), "Early B", $"early-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            // 1. 401 Unauthorized on protected endpoint
            using var anonClient = _fixture.CreateHttpsClient();
            using var unauthResp = await anonClient.GetAsync($"/api/stores/{storeA.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);
            AssertNoStoreHeader(unauthResp);

            // 2. 403 Forbidden (Missing X-CSRF)
            using var custClient = _fixture.CreateHttpsClient();
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture,
                custClient,
                storeA.Slug,
                storeA.Id,
                $"cust-{suffix}@retailflow.test",
                "Customer",
                "Early-Passphrase-2026!");

            using var csrfFailResp = await custClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/checkout",
                new CheckoutCommand(FulfillmentMode.Delivery, null, "Amman"));
            Assert.Equal(HttpStatusCode.Forbidden, csrfFailResp.StatusCode);
            AssertNoStoreHeader(csrfFailResp);

            // 3. 403 Forbidden (Cross-tenant authorization)
            using var crossTenantResp = await custClient.GetAsync($"/api/stores/{storeB.Slug}/cart");
            Assert.Equal(HttpStatusCode.Forbidden, crossTenantResp.StatusCode);
            AssertNoStoreHeader(crossTenantResp);

            // 4. 429 Too Many Requests on covered Auth endpoint
            await using var rateFactory = CreateCustomFactory(new Dictionary<string, string?>
            {
                ["RateLimiting:AuthPermitLimit"] = "1",
                ["RateLimiting:WindowSeconds"] = "60"
            });
            using var rateClient = rateFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            using var firstLogin = await rateClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/auth/login",
                new LoginCommand("nobody@retailflow.test", "Wrong-Passphrase-2026!"));
            Assert.Equal(HttpStatusCode.Unauthorized, firstLogin.StatusCode);
            AssertNoStoreHeader(firstLogin);

            using var secondLogin = await rateClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/auth/login",
                new LoginCommand("nobody@retailflow.test", "Wrong-Passphrase-2026!"));
            Assert.Equal(HttpStatusCode.TooManyRequests, secondLogin.StatusCode);
            AssertNoStoreHeader(secondLogin);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task PublicEndpointsAndStaticFiles_DoNotReceiveNoStore_WhileHealthChecksEmitBuiltInNoCacheHeaders()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Pub Cache", $"pub-cache-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, "Hidden Fulfillment");
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Prod", 5.000m, settings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow);

        var tempWebRoot = Path.Combine(Path.GetTempPath(), $"rf-webroot-{suffix}");
        Directory.CreateDirectory(tempWebRoot);
        await File.WriteAllTextAsync(Path.Combine(tempWebRoot, "app.js"), "console.log('ok');");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory(webRootPath: tempWebRoot);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            using var identityResp = await client.GetAsync($"/api/stores/{store.Slug}");
            Assert.Equal(HttpStatusCode.OK, identityResp.StatusCode);
            AssertNoUnexpectedNoStore(identityResp);

            using var zonesResp = await client.GetAsync($"/api/stores/{store.Slug}/delivery-zones");
            Assert.Equal(HttpStatusCode.OK, zonesResp.StatusCode);
            AssertNoUnexpectedNoStore(zonesResp);

            using var catsResp = await client.GetAsync($"/api/stores/{store.Slug}/catalog/categories");
            Assert.Equal(HttpStatusCode.OK, catsResp.StatusCode);
            AssertNoUnexpectedNoStore(catsResp);

            using var prodsResp = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products");
            Assert.Equal(HttpStatusCode.OK, prodsResp.StatusCode);
            AssertNoUnexpectedNoStore(prodsResp);

            using var prodDetailResp = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products/{product.Id}");
            Assert.Equal(HttpStatusCode.OK, prodDetailResp.StatusCode);
            AssertNoUnexpectedNoStore(prodDetailResp);

            using var liveResp = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);
            AssertHealthCheckBuiltInNoCacheHeaders(liveResp);

            using var readyResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);
            AssertHealthCheckBuiltInNoCacheHeaders(readyResp);

            using var staticResp = await client.GetAsync("/app.js");
            Assert.Equal(HttpStatusCode.OK, staticResp.StatusCode);
            AssertNoUnexpectedNoStore(staticResp);
        }
        finally
        {
            if (Directory.Exists(tempWebRoot))
            {
                Directory.Delete(tempWebRoot, recursive: true);
            }
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task UnhandledException_500OnMarkedEndpoint_ReturnsProblemDetailsWithNoStore()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Err Cache", $"err-cache-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory(configureServices: services =>
            {
                services.AddScoped<ICartService>(_ => new ThrowingCartService(() =>
                    new InvalidOperationException("Simulated unhandled failure for SEC-CODE-07 test.")));
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                store.Slug,
                store.Id,
                $"cust-err-{suffix}@retailflow.test",
                "Err Customer",
                "Error-Passphrase-2026!");

            using var errResp = await client.GetAsync($"/api/stores/{store.Slug}/cart");
            Assert.Equal(HttpStatusCode.InternalServerError, errResp.StatusCode);
            AssertNoStoreHeader(errResp);

            using var doc = await JsonDocument.ParseAsync(await errResp.Content.ReadAsStreamAsync());
            Assert.Equal("internal_server_error", doc.RootElement.GetProperty("code").GetString());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task TransientDependencyFailure_503_ReturnsProblemDetailsWithNoStore()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Transient Cache", $"transient-cache-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory(configureServices: services =>
            {
                services.AddScoped<ICartService>(_ => new ThrowingCartService(() =>
                    new TimeoutException("Simulated SQL Server timeout detail that must not leak.")));
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                store.Slug,
                store.Id,
                $"cust-503-{suffix}@retailflow.test",
                "Transient Customer",
                "Transient-Passphrase-2026!");

            using var errResp = await client.GetAsync($"/api/stores/{store.Slug}/cart");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, errResp.StatusCode);
            AssertNoStoreHeader(errResp);

            var rawBody = await errResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Simulated", rawBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("TimeoutException", rawBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SQL Server", rawBody, StringComparison.OrdinalIgnoreCase);

            using var doc = JsonDocument.Parse(rawBody);
            Assert.Equal(503, doc.RootElement.GetProperty("status").GetInt32());
            Assert.Equal("service_unavailable", doc.RootElement.GetProperty("code").GetString());
            Assert.Equal("Service Temporarily Unavailable", doc.RootElement.GetProperty("title").GetString());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class ThrowingCartService(Func<Exception> exceptionFactory) : ICartService
    {
        public Task<CartDto> GetCartAsync(Guid storeId, Guid customerId, CancellationToken cancellationToken)
            => throw exceptionFactory();

        public Task<CartDto> UpsertItemAsync(Guid storeId, Guid customerId, UpsertCartItemCommand command, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null)
            => throw new NotImplementedException();

        public Task<CartDto> AddItemAsync(Guid storeId, Guid customerId, UpsertCartItemCommand command, Guid operationId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null)
            => throw exceptionFactory();

        public Task<CartDto> RemoveItemAsync(Guid storeId, Guid customerId, Guid productId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null, Guid? variantId = null)
            => throw new NotImplementedException();

        public Task ClearCartAsync(Guid storeId, Guid customerId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null)
            => throw new NotImplementedException();
    }

    private static string ComputeTotp(string base32Secret, DateTimeOffset timestamp)
    {
        var secretBytes = Base32Decode(base32Secret);
        var counter = timestamp.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counterBytes);
        }

        using var hmac = new HMACSHA1(secretBytes);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binaryCode =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);
        return (binaryCode % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = input.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        var bits = 0;
        var value = 0;
        var output = new List<byte>();

        foreach (var ch in cleaned)
        {
            var idx = alphabet.IndexOf(ch);
            if (idx < 0) continue;
            value = (value << 5) | idx;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((value >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return output.ToArray();
    }
}
