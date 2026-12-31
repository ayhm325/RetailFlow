using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Orders;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SavedOrderViewsSqlAndSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private readonly CatalogSqlTestFixture _fixture;

    public SavedOrderViewsSqlAndSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    // -----------------------------------------------------------------------
    // 1. Definition Validator Unit Tests
    // -----------------------------------------------------------------------

    [Fact]
    public void DefinitionValidator_Accepts_Valid_Structured_Definition()
    {
        var dto = new MerchantSavedOrderViewDefinitionDto(
            Version: 1,
            OrderStatus: OrderStatus.Confirmed,
            FulfillmentStatus: FulfillmentStatus.Preparing,
            PaymentStatus: PaymentStatus.Collected,
            FulfillmentMode: FulfillmentMode.Delivery,
            HasPendingDisposition: false,
            FromDate: "2026-12-01",
            ToDate: "2026-12-31",
            SortBy: "total",
            SortDir: "asc");

        var ok = SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
            dto,
            out var normalized,
            out var errorField,
            out var error);

        Assert.True(ok, $"{errorField}: {error}");
        Assert.Equal(OrderStatus.Confirmed, normalized.OrderStatus);
        Assert.Equal(FulfillmentStatus.Preparing, normalized.FulfillmentStatus);
        Assert.Equal(PaymentStatus.Collected, normalized.PaymentStatus);
        Assert.Equal(FulfillmentMode.Delivery, normalized.FulfillmentMode);
        Assert.False(normalized.HasPendingDisposition);
        Assert.Equal("2026-12-01", normalized.FromDate);
        Assert.Equal("2026-12-31", normalized.ToDate);
        Assert.Equal("total", normalized.SortBy);
        Assert.Equal("asc", normalized.SortDir);

        var json = SavedOrderViewDefinitionValidator.Serialize(normalized);
        var desOk = SavedOrderViewDefinitionValidator.TryDeserialize(json, out var roundTrip);
        Assert.True(desOk);
        Assert.Equal(normalized, roundTrip);
    }

    [Theory]
    [InlineData(2, null, null, null, null, null, null, null, null)]
    [InlineData(1, 999, null, null, null, null, null, null, null)]
    [InlineData(1, null, 999, null, null, null, null, null, null)]
    [InlineData(1, null, null, 999, null, null, null, null, null)]
    [InlineData(1, null, null, null, 999, null, null, null, null)]
    [InlineData(1, null, null, null, null, "2026/12/01", null, null, null)]
    [InlineData(1, null, null, null, null, "2026-12-10", "2026-12-01", null, null)]
    [InlineData(1, null, null, null, null, null, null, "customerPhone", "asc")]
    [InlineData(1, null, null, null, null, null, null, "createdAt", "sideways")]
    public void DefinitionValidator_Rejects_Invalid_Fields_Dates_And_Sort(
        int version,
        int? orderStatus,
        int? fulfillmentStatus,
        int? paymentStatus,
        int? fulfillmentMode,
        string? fromDate,
        string? toDate,
        string? sortBy,
        string? sortDir)
    {
        var dto = new MerchantSavedOrderViewDefinitionDto(
            Version: version,
            OrderStatus: orderStatus.HasValue ? (OrderStatus)orderStatus.Value : null,
            FulfillmentStatus: fulfillmentStatus.HasValue ? (FulfillmentStatus)fulfillmentStatus.Value : null,
            PaymentStatus: paymentStatus.HasValue ? (PaymentStatus)paymentStatus.Value : null,
            FulfillmentMode: fulfillmentMode.HasValue ? (FulfillmentMode)fulfillmentMode.Value : null,
            HasPendingDisposition: null,
            FromDate: fromDate,
            ToDate: toDate,
            SortBy: sortBy ?? "createdAt",
            SortDir: sortDir ?? "desc");

        var ok = SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
            dto,
            out _,
            out _,
            out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("{\"version\":1,\"q\":\"0791234567\",\"orderStatus\":1}")]
    [InlineData("{\"version\":1,\"query\":\"secret\",\"sortBy\":\"createdAt\"}")]
    [InlineData("{\"version\":1,\"customerPhone\":\"+962790000000\"}")]
    [InlineData("{\"version\":1,\"page\":3}")]
    [InlineData("{\"version\":1,\"selectedOrderIds\":[\"11111111-1111-1111-1111-111111111111\"]}")]
    public void DefinitionValidator_Rejects_Forbidden_Unmapped_Json_Fields(string rawJson)
    {
        var ok = SavedOrderViewDefinitionValidator.TryDeserialize(rawJson, out _);

        Assert.False(ok);
    }

    // -----------------------------------------------------------------------
    // 2. SQL Integration Tests (Isolation, Constraints, Concurrency, Defaults)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Sql_Service_Enforces_Store_And_Actor_Isolation_UniqueNames_Defaults_Limit_And_IfMatch()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Views Alpha", $"views-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var storeB = Store.Create(Guid.NewGuid(), "Views Beta", $"views-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);

        var owner1 = CreateIdentityUser(storeA.Id, $"owner1-{suffix}@example.com");
        var owner2 = CreateIdentityUser(storeA.Id, $"owner2-{suffix}@example.com");
        var ownerB = CreateIdentityUser(storeB.Id, $"ownerb-{suffix}@example.com");

        await using (var db = _fixture.CreateDbContext())
        {
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Users.AddRange(owner1, owner2, ownerB);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new MerchantSavedOrderViewService(db);

            // Create first view as default
            var v1 = await svc.CreateAsync(
                storeA.Id,
                owner1.Id,
                new CreateSavedOrderViewCommand(
                    "Pending COD",
                    new MerchantSavedOrderViewDefinitionDto(1, OrderStatus.Pending, null, PaymentStatus.Pending, FulfillmentMode.Delivery, null, null, null, "createdAt", "desc"),
                    IsDefault: true),
                CancellationToken.None);

            Assert.True(v1.IsDefault);
            Assert.Equal("Pending COD", v1.Name);

            // Duplicate normalized name for same owner+store throws InvalidOperationException
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateAsync(
                    storeA.Id,
                    owner1.Id,
                    new CreateSavedOrderViewCommand(
                        "  pending cod  ",
                        new MerchantSavedOrderViewDefinitionDto(1, OrderStatus.Pending),
                        IsDefault: false),
                    CancellationToken.None));

            // Different owner in same store CAN use the same name, and does not see owner1's views
            var vOwner2 = await svc.CreateAsync(
                storeA.Id,
                owner2.Id,
                new CreateSavedOrderViewCommand(
                    "Pending COD",
                    new MerchantSavedOrderViewDefinitionDto(1, OrderStatus.Confirmed),
                    IsDefault: true),
                CancellationToken.None);

            var owner1List = await svc.ListAsync(storeA.Id, owner1.Id, CancellationToken.None);
            var owner2List = await svc.ListAsync(storeA.Id, owner2.Id, CancellationToken.None);
            var storeBList = await svc.ListAsync(storeB.Id, owner1.Id, CancellationToken.None);

            Assert.Single(owner1List);
            Assert.Equal(v1.Id, owner1List[0].Id);
            Assert.Single(owner2List);
            Assert.Equal(vOwner2.Id, owner2List[0].Id);
            Assert.Empty(storeBList);

            // Cross-actor and cross-store Get/Delete return null / false
            Assert.Null(await svc.GetByIdAsync(storeA.Id, owner2.Id, v1.Id, CancellationToken.None));
            Assert.Null(await svc.GetByIdAsync(storeB.Id, owner1.Id, v1.Id, CancellationToken.None));
            Assert.False(await svc.DeleteAsync(
                storeA.Id,
                owner2.Id,
                v1.Id,
                IfMatchPrecondition.FromVersion(v1.Version),
                CancellationToken.None));

            // Create second view as default -> atomically clears v1.IsDefault
            var v2 = await svc.CreateAsync(
                storeA.Id,
                owner1.Id,
                new CreateSavedOrderViewCommand(
                    "High Value",
                    new MerchantSavedOrderViewDefinitionDto(1, OrderStatus.Confirmed, null, null, null, null, null, null, "total", "desc"),
                    IsDefault: true),
                CancellationToken.None);

            Assert.True(v2.IsDefault);
            var refreshedV1 = await svc.GetByIdAsync(storeA.Id, owner1.Id, v1.Id, CancellationToken.None);
            Assert.NotNull(refreshedV1);
            Assert.False(refreshedV1!.IsDefault);

            // Stale If-Match throws OrderPreconditionException (HTTP 412)
            await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                svc.UpdateAsync(
                    storeA.Id,
                    owner1.Id,
                    v2.Id,
                    new UpdateSavedOrderViewCommand(
                        "High Value Renamed",
                        v2.Definition),
                    IfMatchPrecondition.FromVersion("stale-version-token"),
                    CancellationToken.None));

            // Current If-Match succeeds
            var updatedV2 = await svc.UpdateAsync(
                storeA.Id,
                owner1.Id,
                v2.Id,
                new UpdateSavedOrderViewCommand(
                    "High Value Renamed",
                    v2.Definition),
                IfMatchPrecondition.FromVersion(v2.Version),
                CancellationToken.None);
            Assert.NotNull(updatedV2);
            Assert.Equal("High Value Renamed", updatedV2!.Name);
            Assert.NotEqual(v2.Version, updatedV2.Version);

            // DuplicateAsync generates unique copy names and non-default state
            var dup1 = await svc.DuplicateAsync(storeA.Id, owner1.Id, updatedV2.Id, CancellationToken.None);
            var dup2 = await svc.DuplicateAsync(storeA.Id, owner1.Id, updatedV2.Id, CancellationToken.None);
            Assert.NotNull(dup1);
            Assert.NotNull(dup2);
            Assert.Equal("High Value Renamed (Copy)", dup1!.Name);
            Assert.Equal("High Value Renamed (Copy 2)", dup2!.Name);
            Assert.False(dup1.IsDefault);
            Assert.False(dup2.IsDefault);

            // SetDefaultAsync switches default back to v1
            var v1DefaultAgain = await svc.SetDefaultAsync(
                storeA.Id,
                owner1.Id,
                v1.Id,
                isDefault: true,
                IfMatchPrecondition.FromVersion(refreshedV1.Version),
                CancellationToken.None);
            Assert.NotNull(v1DefaultAgain);
            Assert.True(v1DefaultAgain!.IsDefault);
            var updatedV2After = await svc.GetByIdAsync(storeA.Id, owner1.Id, updatedV2.Id, CancellationToken.None);
            Assert.False(updatedV2After!.IsDefault);

            // Max 25 limit enforcement
            var currentCount = (await svc.ListAsync(storeA.Id, owner1.Id, CancellationToken.None)).Count;
            for (var i = currentCount; i < MerchantSavedOrderView.MaxPerOwnerPerStore; i++)
            {
                await svc.CreateAsync(
                    storeA.Id,
                    owner1.Id,
                    new CreateSavedOrderViewCommand(
                        $"Filler {i}",
                        new MerchantSavedOrderViewDefinitionDto(1),
                        IsDefault: false),
                    CancellationToken.None);
            }

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateAsync(
                    storeA.Id,
                    owner1.Id,
                    new CreateSavedOrderViewCommand(
                        "Filler 26",
                        new MerchantSavedOrderViewDefinitionDto(1),
                        IsDefault: false),
                    CancellationToken.None));

            // Independent contexts must not race past the per-owner 25-view limit.
            for (var i = 0; i < MerchantSavedOrderView.MaxPerOwnerPerStore - 1; i++)
            {
                await svc.CreateAsync(
                    storeB.Id,
                    ownerB.Id,
                    new CreateSavedOrderViewCommand(
                        $"Quota Seed {i}",
                        new MerchantSavedOrderViewDefinitionDto(1),
                        IsDefault: false),
                    CancellationToken.None);
            }

            async Task<bool> TryCreateAtQuotaAsync(string name)
            {
                await using var concurrentDb = _fixture.CreateDbContext();
                var concurrentService = new MerchantSavedOrderViewService(concurrentDb);
                try
                {
                    await concurrentService.CreateAsync(
                        storeB.Id,
                        ownerB.Id,
                        new CreateSavedOrderViewCommand(
                            name,
                            new MerchantSavedOrderViewDefinitionDto(1),
                            IsDefault: false),
                        CancellationToken.None);
                    return true;
                }
                catch (InvalidOperationException ex) when (
                    ex.Message.Contains("Maximum of", StringComparison.Ordinal))
                {
                    return false;
                }
            }

            var quotaResults = await Task.WhenAll(
                TryCreateAtQuotaAsync("Concurrent quota A"),
                TryCreateAtQuotaAsync("Concurrent quota B"));
            Assert.Single(quotaResults, result => result);
            Assert.Single(quotaResults, result => !result);

            await using (var quotaDb = _fixture.CreateDbContext())
            {
                Assert.Equal(
                    MerchantSavedOrderView.MaxPerOwnerPerStore,
                    await quotaDb.MerchantSavedOrderViews.CountAsync(view =>
                        view.StoreId == storeB.Id && view.OwnerUserId == ownerB.Id));
            }

            // Delete with stale version fails, current version succeeds
            await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                svc.DeleteAsync(
                    storeA.Id,
                    owner1.Id,
                    dup1.Id,
                    IfMatchPrecondition.FromVersion("bad-etag"),
                    CancellationToken.None));
            Assert.True(await svc.DeleteAsync(
                storeA.Id,
                owner1.Id,
                dup1.Id,
                IfMatchPrecondition.FromVersion(dup1.Version),
                CancellationToken.None));
            Assert.Null(await svc.GetByIdAsync(storeA.Id, owner1.Id, dup1.Id, CancellationToken.None));
        }
        finally
        {
            await CleanupStoreAndUsersAsync([storeA.Id, storeB.Id], [owner1.Id, owner2.Id, ownerB.Id]);
        }
    }

    // -----------------------------------------------------------------------
    // 3. API Security & Resource Ownership Tests (401 / 403 / 404 / 412)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Api_Endpoints_Enforce_401_403_CrossStore_CrossActor_And_IfMatch()
    {
        await using var factory = CreateFactory();
        var storeA = await SeedStoreAsync("Sec Alpha", $"sec-a-{Guid.NewGuid():N}"[..16]);
        var storeB = await SeedStoreAsync("Sec Beta", $"sec-b-{Guid.NewGuid():N}"[..16]);

        const string password = "StrongPassword123!@#";
        var (owner1Id, owner1Email) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);
        var (owner2Id, owner2Email) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);
        var (customerId, customerEmail) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.Customer, password);

        try
        {
            // 1. Unauthenticated -> 401
            using var anonClient = CreateHostClient(factory);
            var anonRes = await anonClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders/saved-views");
            Assert.Equal(HttpStatusCode.Unauthorized, anonRes.StatusCode);

            // 2. Customer role -> 403
            using var customerClient = CreateHostClient(factory);
            await SignInAsync(customerClient, storeA.Slug, customerEmail, password, isMerchant: false);
            var custRes = await customerClient.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders/saved-views");
            Assert.Equal(HttpStatusCode.Forbidden, custRes.StatusCode);

            // 3. Owner1 authenticated in Store A
            using var owner1Client = CreateHostClient(factory);
            await SignInAsync(owner1Client, storeA.Slug, owner1Email, password);

            // Cross-store access (Owner1 of Store A requesting Store B) -> 403 (TenantClaimMatchEndpointFilter)
            var crossStoreRes = await owner1Client.GetAsync($"/api/stores/{storeB.Slug}/merchant/orders/saved-views");
            Assert.Equal(HttpStatusCode.Forbidden, crossStoreRes.StatusCode);

            // Owner1 creates a view
            using var createReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/saved-views");
            createReq.Headers.Add("X-CSRF", "1");
            createReq.Content = JsonContent.Create(new CreateSavedOrderViewCommand(
                "Owner1 Private View",
                new MerchantSavedOrderViewDefinitionDto(1, OrderStatus.Confirmed),
                IsDefault: false));
            var createRes = await owner1Client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
            Assert.True(createRes.Headers.ETag is not null);
            var created = await createRes.Content.ReadFromJsonAsync<MerchantSavedOrderViewDto>(JsonOptions);
            Assert.NotNull(created);

            // 4. Owner2 in the SAME store cannot list, get, update, or delete Owner1's view
            using var owner2Client = CreateHostClient(factory);
            await SignInAsync(owner2Client, storeA.Slug, owner2Email, password);

            var owner2List = await owner2Client.GetFromJsonAsync<List<MerchantSavedOrderViewDto>>(
                $"/api/stores/{storeA.Slug}/merchant/orders/saved-views", JsonOptions);
            Assert.NotNull(owner2List);
            Assert.Empty(owner2List!);

            var owner2Get = await owner2Client.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders/saved-views/{created!.Id}");
            Assert.Equal(HttpStatusCode.NotFound, owner2Get.StatusCode);

            using var owner2DeleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/orders/saved-views/{created.Id}");
            owner2DeleteReq.Headers.Add("X-CSRF", "1");
            owner2DeleteReq.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{created.Version}\""));
            var owner2Delete = await owner2Client.SendAsync(owner2DeleteReq);
            Assert.Equal(HttpStatusCode.NotFound, owner2Delete.StatusCode);

            // 5. Stale If-Match returns 412 Precondition Failed
            using var stalePutReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/orders/saved-views/{created.Id}");
            stalePutReq.Headers.Add("X-CSRF", "1");
            stalePutReq.Headers.IfMatch.Add(new EntityTagHeaderValue("\"wrong-version\""));
            stalePutReq.Content = JsonContent.Create(new UpdateSavedOrderViewCommand("Renamed", created.Definition));
            var stalePutRes = await owner1Client.SendAsync(stalePutReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, stalePutRes.StatusCode);
        }
        finally
        {
            await CleanupStoreAndUsersAsync([storeA.Id, storeB.Id], [owner1Id, owner2Id, customerId]);
        }
    }

    private static RetailFlowIdentityUser CreateIdentityUser(Guid storeId, string email)
    {
        var id = Guid.NewGuid();
        return new RetailFlowIdentityUser
        {
            Id = id,
            UserName = id.ToString("N"),
            NormalizedUserName = id.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "Test Owner",
            StoreId = storeId,
            SecurityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            LockoutEnabled = true,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
            });
    }

    private static HttpClient CreateHostClient(WebApplicationFactory<Program> factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://retail.example.com"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });
    }

    private async Task<Store> SeedStoreAsync(string name, string slug)
    {
        var store = Store.Create(Guid.NewGuid(), name, slug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    private async Task<(Guid UserId, string Email)> SeedUserAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        string roleName,
        string password)
    {
        var userId = Guid.NewGuid();
        var email = $"{roleName.ToLowerInvariant()}-{userId:N}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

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
            IdentityCategory = roleName == IdentityRoleNames.MerchantOwner
                ? IdentityCategory.StoreManager
                : IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, roleName)).Succeeded);
        if (roleName == IdentityRoleNames.MerchantOwner)
        {
            await using var seedDb = _fixture.CreateDbContext();
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, userId);
        }
        return (userId, email);
    }

    private static async Task SignInAsync(HttpClient client, string storeSlug, string email, string password, bool isMerchant = true)
    {
        var route = isMerchant
            ? $"/api/stores/{storeSlug}/merchant/auth/login"
            : $"/api/stores/{storeSlug}/auth/login";
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, route);
        loginReq.Headers.Add("X-CSRF", "1");
        loginReq.Content = JsonContent.Create(new
        {
            email,
            password
        });

        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
    }

    private async Task CleanupStoreAndUsersAsync(Guid[] storeIds, Guid[] userIds)
    {
        if (userIds.Length > 0)
        {
            await using var db = _fixture.CreateDbContext();
            await db.MerchantSavedOrderViews.Where(v => userIds.Contains(v.OwnerUserId)).ExecuteDeleteAsync();
            await _fixture.DeleteUsersAsync(userIds);
        }
        await _fixture.DeleteStoresAsync(storeIds);
    }
}
